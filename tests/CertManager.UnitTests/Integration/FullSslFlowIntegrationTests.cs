using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using CertManager.Acme.Clients;
using CertManager.Core.Common;
using CertManager.Core.Entities;
using CertManager.Core.Enums;
using CertManager.Core.Interfaces;
using CertManager.Core.Models;
using CertManager.Infrastructure.Data;
using CertManager.Infrastructure.Diagnostics;
using CertManager.Infrastructure.Hooks;
using CertManager.Infrastructure.Monitoring;
using CertManager.Infrastructure.Security;
using CertManager.Infrastructure.Vault;
using CertManager.Integrations.Iis;
using CertManager.Integrations.Iis.Challenges;
using CertManager.Service.Services;
using CertManager.Service.Workflows;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CertManager.UnitTests.Integration;

/// <summary>
/// End-to-end integration tests covering the full SSL certificate lifecycle and IIS-facing
/// hosting logic on Linux (SQLite persistence, simulated ACME HTTP-01/DNS-01/failover,
/// web.config rewrite/HSTS manipulation, live local TLS 1.2/1.3 SslStream probing,
/// renewal evaluation, hook execution, and encrypted vault backup/restore).
/// Note: Native Windows IIS (applicationHost.config / HTTP.sys / LocalMachine\My) cannot
/// execute on Linux and must be verified on a Windows Server host.
/// </summary>
public class FullSslFlowIntegrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;
    private readonly ServiceProvider _serviceProvider;

    public FullSslFlowIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"certflow_e2e_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "certflow_test.db");

        var services = new ServiceCollection();
        services.AddDbContext<CertManagerDbContext>(options =>
            options.UseSqlite($"Data Source={_dbPath}"));
        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CertManagerDbContext>();
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch { }
    }

    [Theory]
    [InlineData("RS256", "RSA", 2048)]
    [InlineData("RS4096", "RSA", 4096)]
    [InlineData("ES256", "ECDsa", 256)]
    [InlineData("ES384", "ECDsa", 384)]
    public async Task FullSelfSignedWorkflow_HonorsKeyAlgorithm_PersistsSanLinks_AndLinksHttpsBindingOnly(
        string requestedAlgo,
        string expectedKeyType,
        int expectedKeySize)
    {
        // Seed an IIS website with both HTTP (port 80) and HTTPS (port 443) bindings
        Guid httpBindingId;
        Guid httpsBindingId;
        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CertManagerDbContext>();
            var site = new IisWebsite
            {
                IisSiteId = 42,
                WebsiteName = "Corp Portal",
                State = "Started"
            };
            var httpBinding = new IisBinding
            {
                Website = site,
                Protocol = "http",
                Hostname = "portal.example.com",
                Port = 80
            };
            var httpsBinding = new IisBinding
            {
                Website = site,
                Protocol = "https",
                Hostname = "portal.example.com",
                Port = 443,
                SslFlagsSni = true
            };
            httpBindingId = httpBinding.BindingId;
            httpsBindingId = httpsBinding.BindingId;
            db.IisWebsites.Add(site);
            db.IisBindings.AddRange(httpBinding, httpsBinding);
            await db.SaveChangesAsync();
        }

        var installer = new FakeCertificateInstaller();
        var iisAdapter = new FakeIisServerAdapter(Path.Combine(_tempDir, "site_42"));
        var workflow = new CertificateIssuanceWorkflow(
            new FakeAcmeClient(),
            iisAdapter,
            new Http01ChallengeResponder(),
            installer,
            _serviceProvider,
            NullLogger<CertificateIssuanceWorkflow>.Instance);

        var result = await workflow.ExecuteAsync(new CertificateRequestModel
        {
            SiteId = 42,
            SiteName = "Corp Portal",
            DomainName = "portal.example.com, www.portal.example.com",
            ValidationMethod = "SelfSigned",
            KeyAlgorithm = requestedAlgo,
            AutoPruneSupersededCerts = true
        });

        result.Success.Should().BeTrue(result.ErrorMessage);
        result.Thumbprint.Should().NotBeNullOrWhiteSpace();
        result.ExpiresAt.Should().NotBeNull();
        result.ExpiresAt!.Value.Kind.Should().Be(DateTimeKind.Utc);

        // Verify actual cryptographic key generated in exported PFX
        installer.LastBundle.Should().NotBeNull();
        using var cert = new X509Certificate2(installer.LastBundle!.RawData, installer.LastBundle.Password);
        if (expectedKeyType == "RSA")
        {
            using var rsa = cert.GetRSAPublicKey();
            rsa.Should().NotBeNull();
            rsa!.KeySize.Should().Be(expectedKeySize);
        }
        else
        {
            using var ecdsa = cert.GetECDsaPublicKey();
            ecdsa.Should().NotBeNull();
            ecdsa!.KeySize.Should().Be(expectedKeySize);
        }

        // Verify IIS deployment was invoked for port 443 with issued thumbprint
        iisAdapter.DeployedTargets.Should().ContainSingle(d =>
            d.Target.SiteId == 42 &&
            d.Target.Port == 443 &&
            d.Target.Hostname == "portal.example.com" &&
            d.Cert.Thumbprint == result.Thumbprint);

        // Verify SQLite persistence: Certificate, Profile, Domains, CertificateDomains, and HTTPS-only binding link
        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CertManagerDbContext>();
            var savedCert = await db.Certificates
                .Include(c => c.Profile)
                .Include(c => c.CertificateDomains)
                .ThenInclude(cd => cd.Domain)
                .SingleAsync(c => c.Thumbprint == result.Thumbprint);

            savedCert.Profile.Should().NotBeNull();
            savedCert.Profile!.KeyAlgorithm.Should().Be(requestedAlgo);
            savedCert.Profile.AuthorityId.Should().Be("selfsigned");
            savedCert.CertificateDomains.Select(cd => cd.Domain!.DomainName)
                .Should().BeEquivalentTo(new[] { "portal.example.com", "www.portal.example.com" });

            var httpBinding = await db.IisBindings.SingleAsync(b => b.BindingId == httpBindingId);
            var httpsBinding = await db.IisBindings.SingleAsync(b => b.BindingId == httpsBindingId);
            httpBinding.CertificateId.Should().BeNull("HTTP bindings must not be linked to an SSL certificate");
            httpsBinding.CertificateId.Should().Be(savedCert.CertificateId);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcmeHttp01Flow_ProvisionsTokenAndWebConfig_AndCleansUpInFinallyOnSuccessAndFailure(bool failDuringSubmit)
    {
        string webRoot = Path.Combine(_tempDir, failDuringSubmit ? "http01_fail" : "http01_ok");
        Directory.CreateDirectory(webRoot);

        // Pre-seed an existing IIS web.config with HSTS so we verify coexistence
        WindowsSecurityHardener.ApplyHstsToWebConfig(webRoot, 365, includeSubDomains: true, preload: true).Should().BeTrue();

        const string token = "e2e-token-abc123";
        const string keyAuthz = "e2e-token-abc123.thumbprint";
        bool tokenExistedDuringSubmit = false;
        string? observedTokenBody = null;
        string challengeFilePath = Path.Combine(webRoot, ".well-known", "acme-challenge", token);

        var acmeClient = new FakeAcmeClient
        {
            ChallengesToReturn = new[]
            {
                new AcmeChallengeItem(
                    Domain: "shop.example.com",
                    Token: token,
                    KeyAuthorization: keyAuthz,
                    DnsTxtValue: string.Empty,
                    ChallengeType: "http-01",
                    ChallengeContext: null!)
            },
            OnSubmitChallenge = _ =>
            {
                tokenExistedDuringSubmit = File.Exists(challengeFilePath);
                if (tokenExistedDuringSubmit)
                {
                    observedTokenBody = File.ReadAllText(challengeFilePath);
                }
                if (failDuringSubmit)
                {
                    throw new InvalidOperationException("Simulated ACME validation failure");
                }
            }
        };

        var installer = new FakeCertificateInstaller();
        var iisAdapter = new FakeIisServerAdapter(webRoot);
        var workflow = new CertificateIssuanceWorkflow(
            acmeClient,
            iisAdapter,
            new Http01ChallengeResponder(),
            installer,
            _serviceProvider,
            NullLogger<CertificateIssuanceWorkflow>.Instance);

        var result = await workflow.ExecuteAsync(new CertificateRequestModel
        {
            SiteId = 7,
            SiteName = "Shop",
            DomainName = "shop.example.com",
            ContactEmail = "ops@example.com",
            CertificateAuthority = "LetsEncrypt",
            ValidationMethod = "Http01",
            KeyAlgorithm = "ES256"
        });

        tokenExistedDuringSubmit.Should().BeTrue("HTTP-01 token file must be on disk when SubmitChallengeAsync runs");
        observedTokenBody.Should().Be(keyAuthz);
        File.Exists(challengeFilePath).Should().BeFalse("HTTP-01 token file must be cleaned up in finally even on failure");

        if (failDuringSubmit)
        {
            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Contain("Simulated ACME validation failure");
            iisAdapter.DeployedTargets.Should().BeEmpty();
        }
        else
        {
            result.Success.Should().BeTrue(result.ErrorMessage);
            iisAdapter.DeployedTargets.Should().ContainSingle(d => d.Target.SiteId == 7 && d.Cert.Thumbprint == result.Thumbprint);
        }

        // Verify original HSTS header in web.config was preserved
        var doc = XDocument.Load(Path.Combine(webRoot, "web.config"));
        var hsts = doc.Descendants("add").FirstOrDefault(e => (string?)e.Attribute("name") == "Strict-Transport-Security");
        hsts.Should().NotBeNull();
        ((string?)hsts!.Attribute("value")).Should().Be("max-age=31536000; includeSubDomains; preload");
    }

    [Fact]
    public async Task MultiCaFailoverAndWildcardSan_FallsBackToZeroSsl_AndMatchesDiscoveryEngine()
    {
        int orderAttempts = 0;
        var acmeClient = new FakeAcmeClient
        {
            OnCreateOrder = (domains, _) =>
            {
                orderAttempts++;
                if (orderAttempts == 1)
                {
                    throw new InvalidOperationException("Let's Encrypt rate limit exceeded");
                }
                // Return empty list to simulate already-valid authorizations after failover
                return Array.Empty<AcmeChallengeItem>();
            }
        };

        var workflow = new CertificateIssuanceWorkflow(
            acmeClient,
            new FakeIisServerAdapter(Path.Combine(_tempDir, "wildcard_site")),
            new Http01ChallengeResponder(),
            new FakeCertificateInstaller(),
            _serviceProvider,
            NullLogger<CertificateIssuanceWorkflow>.Instance);

        var result = await workflow.ExecuteAsync(new CertificateRequestModel
        {
            SiteId = 10,
            DomainName = "*.example.com, example.com",
            ContactEmail = "admin@example.com",
            CertificateAuthority = "LetsEncrypt",
            FallbackCertificateAuthority = "ZeroSSL",
            EnableCaFallback = true,
            IsStaging = false,
            ValidationMethod = "Dns01",
            KeyAlgorithm = "RS256"
        });

        result.Success.Should().BeTrue(result.ErrorMessage);
        orderAttempts.Should().Be(2);

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CertManagerDbContext>();
        var allCerts = await db.Certificates
            .Include(c => c.Profile)
            .Include(c => c.CertificateDomains)
            .ThenInclude(cd => cd.Domain)
            .ToListAsync();

        var saved = allCerts.Single(c => c.Thumbprint == result.Thumbprint);
        saved.Issuer.Should().Be("ZeroSSL");
        saved.Profile!.AuthorityId.Should().Be("zerossl");
        saved.CertificateDomains.Select(cd => cd.Domain!.DomainName)
            .Should().BeEquivalentTo(new[] { "*.example.com", "example.com" });

        // SiteAutoDiscoveryEngine must match both subdomain and apex using persisted CertificateDomain links
        SiteAutoDiscoveryEngine.FindMatchingCertificate("api.example.com", allCerts)!.Thumbprint.Should().Be(result.Thumbprint);
        SiteAutoDiscoveryEngine.FindMatchingCertificate("example.com", allCerts)!.Thumbprint.Should().Be(result.Thumbprint);
        SiteAutoDiscoveryEngine.FindMatchingCertificate("other.org", allCerts).Should().BeNull();
    }

    [Fact]
    public async Task IisHstsWebConfig_CreatesUpdatesDeduplicates_AndPreservesMalformedXml()
    {
        // Without path resolver, non-Windows / unavailable IIS must honestly return false
        var noResolverHardener = new WindowsSecurityHardener();
        (await noResolverHardener.EnableIisHstsAsync(1)).Should().BeFalse();

        string webRoot = Path.Combine(_tempDir, "hsts_site");
        var hardener = new WindowsSecurityHardener(siteId => siteId == 1 ? webRoot : null);

        (await hardener.EnableIisHstsAsync(999)).Should().BeFalse("unknown site ID");
        (await hardener.EnableIisHstsAsync(1, maxAgeDays: -1)).Should().BeFalse("negative max-age");

        // Create HSTS header
        (await hardener.EnableIisHstsAsync(1, maxAgeDays: 180, includeSubDomains: true, preload: false)).Should().BeTrue();
        string webConfigPath = Path.Combine(webRoot, "web.config");
        var doc1 = XDocument.Load(webConfigPath);
        var entries1 = doc1.Descendants("add").Where(e => (string?)e.Attribute("name") == "Strict-Transport-Security").ToList();
        entries1.Should().ContainSingle();
        ((string?)entries1[0].Attribute("value")).Should().Be($"max-age={180 * 86400}; includeSubDomains");

        // Update existing HSTS header without creating duplicate entries
        (await hardener.EnableIisHstsAsync(1, maxAgeDays: 365, includeSubDomains: true, preload: true)).Should().BeTrue();
        var doc2 = XDocument.Load(webConfigPath);
        var entries2 = doc2.Descendants("add").Where(e => (string?)e.Attribute("name") == "Strict-Transport-Security").ToList();
        entries2.Should().ContainSingle();
        ((string?)entries2[0].Attribute("value")).Should().Be("max-age=31536000; includeSubDomains; preload");

        // Malformed web.config must never be overwritten
        string brokenRoot = Path.Combine(_tempDir, "broken_site");
        Directory.CreateDirectory(brokenRoot);
        string brokenConfig = Path.Combine(brokenRoot, "web.config");
        const string corruptedContent = "<configuration><unclosed>";
        File.WriteAllText(brokenConfig, corruptedContent);
        WindowsSecurityHardener.ApplyHstsToWebConfig(brokenRoot).Should().BeFalse();
        File.ReadAllText(brokenConfig).Should().Be(corruptedContent);
    }

    [Fact]
    public async Task LiveLocalTlsLoopbackServer_DetectsProtocolCipherHsts_AndGradesExpiredAndNotYetValidCerts()
    {
        // 1. Valid self-signed cert serving HTTP/1.1 + HSTS over TLS 1.2/1.3
        using var validCert = CreateTestCert("CN=127.0.0.1", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(90));
        await using (var server = new LocalTlsTestServer(validCert, includeHsts: true))
        {
            var inspector = new LiveTlsInspector();
            var res = await inspector.InspectLiveDomainAsync("127.0.0.1", server.Port);

            res.IsReachable.Should().BeTrue();
            res.HandshakeSuccess.Should().BeTrue();
            res.NegotiatedProtocol.Should().Match(p => p.Contains("Tls12") || p.Contains("Tls13"));
            res.CipherSuite.Should().NotBeNullOrWhiteSpace().And.NotBe("Unknown");
            res.CertificateThumbprint.Should().Be(validCert.Thumbprint);
            res.IsSelfSigned.Should().BeTrue();
            res.IsExpired.Should().BeFalse();
            res.DaysRemaining.Should().BeGreaterThan(80);
            res.HstsHeaderPresent.Should().BeTrue();
            res.HstsHeaderValue.Should().Be("max-age=31536000; includeSubDomains; preload");
            res.OverallGrade.Should().Be("C", "self-signed certificate should be graded C, not A+");

            // HttpsHealthChecker must reject untrusted self-signed chain
            var checker = new HttpsHealthChecker(NullLogger<HttpsHealthChecker>.Instance);
            var health = await checker.CheckEndpointAsync("127.0.0.1", server.Port);
            health.IsHealthy.Should().BeFalse("untrusted self-signed cert must fail strict chain validation");
        }

        // 2. Expired certificate must receive grade F
        using var expiredCert = CreateTestCert("CN=127.0.0.1", DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(-1));
        await using (var server = new LocalTlsTestServer(expiredCert, includeHsts: false))
        {
            var inspector = new LiveTlsInspector();
            var res = await inspector.InspectLiveDomainAsync("127.0.0.1", server.Port);

            res.HandshakeSuccess.Should().BeTrue();
            res.IsExpired.Should().BeTrue();
            res.OverallGrade.Should().Be("F");
        }

        // 3. Not-yet-valid certificate must receive grade F
        using var futureCert = CreateTestCert("CN=127.0.0.1", DateTimeOffset.UtcNow.AddDays(5), DateTimeOffset.UtcNow.AddDays(95));
        await using (var server = new LocalTlsTestServer(futureCert, includeHsts: false))
        {
            var inspector = new LiveTlsInspector();
            var res = await inspector.InspectLiveDomainAsync("127.0.0.1", server.Port);

            res.HandshakeSuccess.Should().BeTrue();
            res.OverallGrade.Should().Be("F");
        }
    }

    [Fact]
    public async Task RenewalPolicyHookAndVaultRoundTrip_WorkEndToEnd()
    {
        // Renewal policy & 90-day timeline evaluation
        var healthyCert = new CertificateRecord
        {
            Subject = "CN=healthy.example.com",
            NotBefore = DateTime.UtcNow.AddDays(-10),
            NotAfter = DateTime.UtcNow.AddDays(80),
            Status = CertificateStatus.Active
        };
        var dueCert = new CertificateRecord
        {
            Subject = "CN=due.example.com",
            NotBefore = DateTime.UtcNow.AddDays(-70),
            NotAfter = DateTime.UtcNow.AddDays(20),
            Status = CertificateStatus.Active
        };
        var profile = new CertificateProfile { RenewalThresholdPercent = 33 };

        RenewalPolicyEvaluator.ShouldRenew(healthyCert, profile).Should().BeFalse();
        RenewalPolicyEvaluator.ShouldRenew(dueCert, profile).Should().BeTrue();
        RenewalTimelineInfo.FromCertificate(dueCert).ZoneLabel.Should().NotBeNullOrWhiteSpace();

        // Post-renewal hook execution with variable interpolation (Linux-safe)
        if (!OperatingSystem.IsWindows())
        {
            var hookExecutor = new RenewalHookExecutor();
            var hookResult = await hookExecutor.ExecuteHookAsync(
                new RenewalHookConfig
                {
                    Name = "Echo Hook",
                    HookType = RenewalHookType.CustomExecutable,
                    ScriptOrTarget = "/bin/echo",
                    Arguments = "renewed {Domain} {Thumbprint}",
                    TimeoutSeconds = 10
                },
                "app.example.com",
                "ABCDEF123456");

            hookResult.Success.Should().BeTrue(hookResult.StandardError);
            hookResult.ExitCode.Should().Be(0);
            hookResult.StandardOutput.Trim().Should().Be("renewed app.example.com ABCDEF123456");
        }

        // Encrypted vault backup & restore round-trip
        var vaultManager = new VaultBackupManager();
        string vaultPath = Path.Combine(_tempDir, "certflow_backup.vault");
        string passphrase = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        string payload = JsonSerializer.Serialize(new
        {
            SchemaVersion = 2,
            Certificates = new[]
            {
                new { Subject = "app.example.com", Thumbprint = "ABCDEF123456", AuthorityId = "letsencrypt" }
            }
        });

        (await vaultManager.ExportVaultToFileAsync(vaultPath, passphrase, payload)).Should().BeTrue();
        string restored = await vaultManager.ImportVaultFromFileAsync(vaultPath, passphrase);
        restored.Should().Be(payload);

        Func<Task> wrongPass = async () => await vaultManager.ImportVaultFromFileAsync(vaultPath, "wrong-passphrase");
        await wrongPass.Should().ThrowAsync<Exception>();
    }

    private static X509Certificate2 CreateTestCert(string subject, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        san.AddDnsName("localhost");
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
        using var temp = req.CreateSelfSigned(notBefore, notAfter);
        // Re-import via PFX so SslStream has an exportable private key on all platforms
        var pfx = temp.Export(X509ContentType.Pfx, "test");
        return new X509Certificate2(pfx, "test");
    }

    private sealed class LocalTlsTestServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly X509Certificate2 _cert;
        private readonly bool _includeHsts;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _acceptLoop;

        public int Port { get; }

        public LocalTlsTestServer(X509Certificate2 cert, bool includeHsts)
        {
            _cert = cert;
            _includeHsts = includeHsts;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _acceptLoop = Task.Run(AcceptLoopAsync);
        }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch
                {
                    break;
                }

                _ = HandleClientAsync(client);
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    await using var ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                    await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = _cert,
                        ClientCertificateRequired = false,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                        CertificateRevocationCheckMode = X509RevocationMode.NoCheck
                    }, _cts.Token);

                    // Drain the HTTP request headers
                    var buffer = new byte[1024];
                    _ = await ssl.ReadAsync(buffer, _cts.Token);

                    string hstsHeader = _includeHsts
                        ? "Strict-Transport-Security: max-age=31536000; includeSubDomains; preload\r\n"
                        : string.Empty;
                    string response = $"HTTP/1.1 200 OK\r\nContent-Length: 2\r\n{hstsHeader}Connection: close\r\n\r\nOK";
                    byte[] responseBytes = Encoding.ASCII.GetBytes(response);
                    await ssl.WriteAsync(responseBytes, _cts.Token);
                    await ssl.FlushAsync(_cts.Token);
                }
                catch { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _acceptLoop; } catch { }
            _cts.Dispose();
        }
    }

    private sealed class FakeAcmeClient : IAcmeCertificateClient
    {
        public IReadOnlyList<AcmeChallengeItem> ChallengesToReturn { get; set; } = Array.Empty<AcmeChallengeItem>();
        public Func<IReadOnlyList<string>, string, IReadOnlyList<AcmeChallengeItem>>? OnCreateOrder { get; set; }
        public Action<AcmeChallengeItem>? OnSubmitChallenge { get; set; }

        public Task<string> InitializeAccountAsync(string email, bool isStaging, CancellationToken cancellationToken = default)
            => Task.FromResult("https://acme.test/acct/1");

        public Task<string> InitializeAccountWithDirectoryAsync(string email, Uri directoryUri, CancellationToken cancellationToken = default)
            => Task.FromResult($"https://acme.test/acct?dir={directoryUri.Host}");

        public Task<IReadOnlyList<AcmeChallengeItem>> CreateOrderAndGetChallengesAsync(
            IReadOnlyList<string> domains,
            string validationMethod = "Http01",
            CancellationToken cancellationToken = default)
        {
            if (OnCreateOrder != null)
            {
                return Task.FromResult(OnCreateOrder(domains, validationMethod));
            }
            return Task.FromResult(ChallengesToReturn);
        }

        public Task<bool> SubmitChallengeAsync(AcmeChallengeItem challengeItem, CancellationToken cancellationToken = default)
        {
            OnSubmitChallenge?.Invoke(challengeItem);
            return Task.FromResult(true);
        }

        public Task<byte[]> FinalizeOrderAndExportPfxAsync(
            string friendlyName,
            string password,
            IReadOnlyList<string>? sanDomains = null,
            string keyAlgorithm = "RS256",
            CancellationToken cancellationToken = default)
        {
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest($"CN={friendlyName}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            foreach (var d in (sanDomains ?? new[] { friendlyName }))
            {
                san.AddDnsName(d);
            }
            req.CertificateExtensions.Add(san.Build());
            using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(90));
            return Task.FromResult(cert.Export(X509ContentType.Pfx, password));
        }
    }

    private sealed class FakeCertificateInstaller : ICertificateInstaller
    {
        public CertificateBundle? LastBundle { get; private set; }
        public int CleanupCalls { get; private set; }

        public Task<InstalledCertificate> InstallAsync(CertificateBundle certificate, InstallOptions options, CancellationToken cancellationToken = default)
        {
            LastBundle = certificate;
            return Task.FromResult(new InstalledCertificate(certificate.Thumbprint, options.StoreName, options.StoreLocation));
        }

        public Task<bool> IsInstalledAsync(CertificateReference certificate, CancellationToken cancellationToken = default)
            => Task.FromResult(LastBundle?.Thumbprint == certificate.Thumbprint);

        public Task<int> CleanupSupersededCertificatesAsync(string subjectName, string keepThumbprint, InstallOptions options, CancellationToken cancellationToken = default)
        {
            CleanupCalls++;
            return Task.FromResult(0);
        }
    }

    private sealed class FakeIisServerAdapter : IIisServerAdapter
    {
        private readonly string _webRoot;
        public List<(CertificateReference Cert, DeploymentTarget Target)> DeployedTargets { get; } = new();

        public FakeIisServerAdapter(string webRoot) => _webRoot = webRoot;

        public bool IsIisAvailable() => true;
        public string? GetWebsitePhysicalPath(long siteId) => _webRoot;

        public Task<IReadOnlyList<ManagedWebsite>> DiscoverWebsitesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ManagedWebsite>>(Array.Empty<ManagedWebsite>());

        public Task<IReadOnlyList<DiscoveredIisSite>> DiscoverDetailedWebsitesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<DiscoveredIisSite>>(Array.Empty<DiscoveredIisSite>());

        public Task<DeploymentResult> DeployCertificateAsync(CertificateReference certificate, DeploymentTarget target, CancellationToken cancellationToken = default)
        {
            DeployedTargets.Add((certificate, target));
            return Task.FromResult(new DeploymentResult(true, null, null));
        }

        public Task<HealthCheckResult> VerifyAsync(DeploymentTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult(new HealthCheckResult(true, "Verified"));

        public bool IsHttpsRedirectEnabled(long siteId) => false;
        public Task<bool> SetHttpsRedirectAsync(long siteId, bool enable, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
