using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CertManager.Core.Models;
using CertManager.Infrastructure.Data;
using CertManager.Infrastructure.Diagnostics;
using CertManager.Infrastructure.Hooks;
using CertManager.Infrastructure.Ipc;
using CertManager.Infrastructure.Monitoring;
using CertManager.Integrations.Iis;
using CertManager.Integrations.Iis.Challenges;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CertManager.UnitTests;

public class AuditRegressionTests
{
    [Theory]
    [InlineData("[::1]:443:example.com", "[::1]", 443, "example.com")]
    [InlineData("[2001:db8::1]:8443:", "[2001:db8::1]", 8443, "")]
    [InlineData("*:443:api.example.com", "*", 443, "api.example.com")]
    [InlineData("10.0.0.5:80:", "10.0.0.5", 80, "")]
    [InlineData(":443:host.local", "*", 443, "host.local")]
    public void IisServerAdapter_ParseBindingInfo_HandlesIpv4AndIpv6(
        string raw,
        string expectedIp,
        int expectedPort,
        string expectedHost)
    {
        var (ip, port, host) = IisServerAdapter.ParseBindingInfo(raw, "https");
        Assert.Equal(expectedIp, ip);
        Assert.Equal(expectedPort, port);
        Assert.Equal(expectedHost, host);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(70000)]
    public async Task LiveTlsInspector_InvalidPort_ReturnsGradeF(int port)
    {
        var inspector = new LiveTlsInspector();
        var result = await inspector.InspectLiveDomainAsync("example.com", port);
        Assert.False(result.HandshakeSuccess);
        Assert.Equal("F", result.OverallGrade);
        Assert.Contains("Invalid port", result.GradeExplanation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99999)]
    public async Task HttpsHealthChecker_InvalidPort_ReturnsUnhealthy(int port)
    {
        var checker = new HttpsHealthChecker(NullLogger<HttpsHealthChecker>.Instance);
        var result = await checker.CheckEndpointAsync("example.com", port);
        Assert.False(result.IsHealthy);
        Assert.Contains("Invalid port", result.StatusMessage);
    }

    [Theory]
    [InlineData("Svc%PATH%")]
    [InlineData("Svc$(whoami)")]
    [InlineData("Svc^&calc")]
    [InlineData("Svc;rm")]
    public async Task RenewalHookExecutor_ServiceRestart_RejectsShellMetacharacters(string badServiceName)
    {
        var executor = new RenewalHookExecutor();
        var config = new RenewalHookConfig
        {
            HookType = RenewalHookType.WindowsServiceRestart,
            ScriptOrTarget = badServiceName
        };

        var result = await executor.ExecuteHookAsync(config, "example.com", "AABBCC");
        Assert.False(result.Success);
        Assert.Contains("Invalid service name", result.StandardError);
    }

    [Fact]
    public async Task DatabaseBackupManager_RestoreSelf_ThrowsInvalidOperationException()
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"certflow_self_{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<CertManagerDbContext>()
                .UseSqlite($"Data Source={tempDb}")
                .Options;
            using (var ctx = new CertManagerDbContext(options))
            {
                await ctx.Database.EnsureCreatedAsync();

                var manager = new DatabaseBackupManager(ctx, NullLogger<DatabaseBackupManager>.Instance);
                await Assert.ThrowsAsync<InvalidOperationException>(() => manager.RestoreBackupAsync(tempDb));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }
    }

    [Fact]
    public async Task IpcMessageFraming_EofAfterHeader_ThrowsEndOfStreamException()
    {
        using var stream = new MemoryStream(BitConverter.GetBytes(16)); // Header promises 16 bytes, 0 follow
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            IpcMessageFraming.ReadMessageAsync<string>(stream, CancellationToken.None));
    }

    [Theory]
    [InlineData("C:evil")]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    public async Task Http01ChallengeResponder_InvalidToken_ThrowsArgumentException(string badToken)
    {
        var responder = new Http01ChallengeResponder();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            responder.ProvisionChallengeAsync(Path.GetTempPath(), badToken, "key-auth"));
    }

    [Fact]
    public async Task LiveTlsInspector_UnbracketedIpv6_DoesNotCorruptHostWithPortParse()
    {
        var inspector = new LiveTlsInspector();
        var result = await inspector.InspectLiveDomainAsync("::1", 443);
        Assert.Equal("::1", result.Domain);
        Assert.Equal(443, result.Port);
    }
}
