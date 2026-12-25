using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using CertManager.Core.Interfaces;
using CertManager.Core.Models;
using Microsoft.Web.Administration;

namespace CertManager.Integrations.Iis;

public interface IIisServerAdapter : IServerAdapter
{
    bool IsIisAvailable();
    string? GetWebsitePhysicalPath(long siteId);
    Task<IReadOnlyList<DiscoveredIisSite>> DiscoverDetailedWebsitesAsync(CancellationToken cancellationToken = default);
    bool IsHttpsRedirectEnabled(long siteId);
    Task<bool> SetHttpsRedirectAsync(long siteId, bool enable, CancellationToken cancellationToken = default);
}

public class IisServerAdapter : IIisServerAdapter
{
    public bool IsIisAvailable()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        string configPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "inetsrv", "config", "applicationHost.config");

        return File.Exists(configPath);
    }

    public string? GetWebsitePhysicalPath(long siteId)
    {
        if (!IsIisAvailable()) return null;

        try
        {
            using var serverManager = new ServerManager();
            var site = serverManager.Sites.FirstOrDefault(s => s.Id == siteId);
            var rootApp = site?.Applications.FirstOrDefault(a => a.Path == "/");
            var rootVdir = rootApp?.VirtualDirectories.FirstOrDefault(v => v.Path == "/");
            string? rawPath = rootVdir?.PhysicalPath;
            return !string.IsNullOrWhiteSpace(rawPath) ? Environment.ExpandEnvironmentVariables(rawPath) : null;
        }
        catch
        {
            return null;
        }
    }

    public Task<IReadOnlyList<ManagedWebsite>> DiscoverWebsitesAsync(CancellationToken cancellationToken = default)
    {
        var detailed = DiscoverDetailedWebsitesCore();
        var result = detailed.Select(d => new ManagedWebsite(
            d.SiteId,
            d.SiteName,
            d.State,
            d.Bindings.Select(b => $"{b.Protocol}://{b.Hostname}:{b.Port}").ToList()
        )).ToList();

        return Task.FromResult<IReadOnlyList<ManagedWebsite>>(result);
    }

    public Task<IReadOnlyList<DiscoveredIisSite>> DiscoverDetailedWebsitesAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(DiscoverDetailedWebsitesCore());
    }

    private IReadOnlyList<DiscoveredIisSite> DiscoverDetailedWebsitesCore()
    {
        if (!IsIisAvailable())
        {
            return Array.Empty<DiscoveredIisSite>();
        }

        var results = new List<DiscoveredIisSite>();

        try
        {
            using var serverManager = new ServerManager();
            foreach (var site in serverManager.Sites)
            {
                string siteState = "Unknown";
                try
                {
                    siteState = site.State.ToString();
                }
                catch { }

                var bindings = new List<DiscoveredBinding>();
                var hostnames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool hasHttps = false;

                foreach (var b in site.Bindings)
                {
                    string protocol = b.Protocol;
                    string bindingInfo = b.BindingInformation ?? string.Empty;
                    var (parsedIp, parsedPort, parsedHost) = ParseBindingInfo(bindingInfo, protocol);
                    string ip = !string.IsNullOrWhiteSpace(parsedIp) ? parsedIp : (b.EndPoint?.Address?.ToString() ?? "*");
                    int port = parsedPort ?? (b.EndPoint?.Port ?? (protocol.Equals("https", StringComparison.OrdinalIgnoreCase) ? 443 : 80));
                    string host = !string.IsNullOrWhiteSpace(b.Host) ? b.Host : parsedHost;
                    bool isHttps = protocol.Equals("https", StringComparison.OrdinalIgnoreCase);

                    string? thumbprint = null;
                    if (b.CertificateHash != null && b.CertificateHash.Length > 0)
                    {
                        thumbprint = Convert.ToHexString(b.CertificateHash);
                    }

                    if (isHttps && !string.IsNullOrWhiteSpace(thumbprint))
                    {
                        hasHttps = true;
                    }

                    if (!string.IsNullOrWhiteSpace(host))
                    {
                        hostnames.Add(host);
                    }

                    bool sni = false;
                    try
                    {
                        var sslFlagsAttr = b.Attributes["sslFlags"];
                        if (sslFlagsAttr != null && sslFlagsAttr.Value != null)
                        {
                            int flags = Convert.ToInt32(sslFlagsAttr.Value);
                            sni = (flags & 1) != 0;
                        }
                    }
                    catch { }

                    bindings.Add(new DiscoveredBinding(protocol, host, port, ip, sni, thumbprint));
                }

                bool hasRedirect = IsHttpsRedirectEnabled(site.Id);
                results.Add(new DiscoveredIisSite(
                    site.Id,
                    site.Name,
                    siteState,
                    hasHttps,
                    bindings,
                    hostnames.ToList(),
                    hasRedirect
                ));
            }
        }
        catch { }

        return results;
    }

    public Task<DeploymentResult> DeployCertificateAsync(
        CertificateReference certificate,
        DeploymentTarget target,
        CancellationToken cancellationToken = default)
    {
        if (!IsIisAvailable())
        {
            return Task.FromResult(new DeploymentResult(true, null, null));
        }

        string? previousThumbprint = null;

        try
        {
            if (string.IsNullOrWhiteSpace(certificate.Thumbprint))
            {
                return Task.FromResult(new DeploymentResult(false, "Certificate thumbprint cannot be null or empty.", null));
            }

            string cleanThumbprint = certificate.Thumbprint.Replace(" ", "").Replace(":", "").Trim();
            byte[] certHash = Convert.FromHexString(cleanThumbprint);

            using var serverManager = new ServerManager();
            var site = serverManager.Sites.FirstOrDefault(s => s.Id == target.SiteId);
            if (site == null)
            {
                return Task.FromResult(new DeploymentResult(false, $"IIS Site with ID {target.SiteId} not found.", null));
            }

            int GetPort(Binding b) => b.EndPoint?.Port ??
                (ParseBindingInfo(b.BindingInformation ?? string.Empty, b.Protocol).Port ??
                (b.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) ? 443 : 80));

            string GetHost(Binding b) => !string.IsNullOrEmpty(b.Host) ? b.Host :
                ParseBindingInfo(b.BindingInformation ?? string.Empty, b.Protocol).Host;

            // Look for existing HTTPS binding matching target hostname/port
            var existingBinding = site.Bindings.FirstOrDefault(b =>
                b.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                GetPort(b) == target.Port &&
                string.Equals(GetHost(b), target.Hostname, StringComparison.OrdinalIgnoreCase));

            // If no exact hostname match, check for an unconfigured placeholder HTTPS binding on target.Port
            // (i.e. empty hostname AND NO certificate hash bound to it)
            if (existingBinding == null && !string.IsNullOrWhiteSpace(target.Hostname))
            {
                existingBinding = site.Bindings.FirstOrDefault(b =>
                    b.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                    GetPort(b) == target.Port &&
                    string.IsNullOrWhiteSpace(GetHost(b)) &&
                    (b.CertificateHash == null || b.CertificateHash.Length == 0));
            }

            if (existingBinding != null)
            {
                if (existingBinding.CertificateHash != null && existingBinding.CertificateHash.Length > 0)
                {
                    previousThumbprint = Convert.ToHexString(existingBinding.CertificateHash);
                }

                existingBinding.CertificateHash = certHash;
                existingBinding.CertificateStoreName = certificate.StoreName;

                if (!string.IsNullOrWhiteSpace(target.Hostname))
                {
                    existingBinding.BindingInformation = $"{target.IpAddress}:{target.Port}:{target.Hostname}";
                    try
                    {
                        existingBinding.SetAttributeValue("sslFlags", (int)SslFlags.Sni);
                    }
                    catch { }
                }
            }
            else
            {
                // Create new HTTPS binding with SNI flag enabled
                string bindingInfo = $"{target.IpAddress}:{target.Port}:{target.Hostname}";
                var sslFlags = string.IsNullOrWhiteSpace(target.Hostname) ? SslFlags.None : SslFlags.Sni;
                site.Bindings.Add(bindingInfo, certHash, certificate.StoreName, sslFlags);
            }

            serverManager.CommitChanges();
            return Task.FromResult(new DeploymentResult(true, null, previousThumbprint));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new DeploymentResult(false, $"Failed to commit IIS binding changes: {ex.Message}", previousThumbprint));
        }
    }

    public Task<HealthCheckResult> VerifyAsync(
        DeploymentTarget target,
        CancellationToken cancellationToken = default)
    {
        if (!IsIisAvailable())
        {
            return Task.FromResult(new HealthCheckResult(true, "IIS not present on this host; simulated verification passed."));
        }

        try
        {
            using var serverManager = new ServerManager();
            var site = serverManager.Sites.FirstOrDefault(s => s.Id == target.SiteId);
            if (site == null)
            {
                return Task.FromResult(new HealthCheckResult(false, $"IIS Site with ID {target.SiteId} not found."));
            }

            int GetPort(Binding b) => b.EndPoint?.Port ??
                (ParseBindingInfo(b.BindingInformation ?? string.Empty, b.Protocol).Port ??
                (b.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) ? 443 : 80));

            string GetHost(Binding b) => !string.IsNullOrEmpty(b.Host) ? b.Host :
                ParseBindingInfo(b.BindingInformation ?? string.Empty, b.Protocol).Host;

            bool verified = site.Bindings.Any(b =>
                b.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) &&
                GetPort(b) == target.Port &&
                b.CertificateHash != null && b.CertificateHash.Length > 0 &&
                (string.IsNullOrWhiteSpace(target.Hostname) || string.Equals(GetHost(b), target.Hostname, StringComparison.OrdinalIgnoreCase)));

            if (!verified)
            {
                return Task.FromResult(new HealthCheckResult(false, $"No active HTTPS binding with valid certificate found for {target.Hostname}:{target.Port} on site '{site.Name}'."));
            }

            return Task.FromResult(new HealthCheckResult(true, $"HTTPS binding for {target.Hostname}:{target.Port} verified on site '{site.Name}'."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new HealthCheckResult(false, $"Verification failed: {ex.Message}"));
        }
    }

    public bool IsHttpsRedirectEnabled(long siteId)
    {
        string? webRoot = GetWebsitePhysicalPath(siteId);
        if (string.IsNullOrWhiteSpace(webRoot) || !Directory.Exists(webRoot)) return false;

        string webConfigPath = Path.Combine(webRoot, "web.config");
        if (!File.Exists(webConfigPath)) return false;

        try
        {
            var doc = XDocument.Load(webConfigPath);
            var rules = doc.Element("configuration")
                ?.Element("system.webServer")
                ?.Element("rewrite")
                ?.Element("rules")
                ?.Elements("rule");

            if (rules == null) return false;

            return rules.Any(r =>
            {
                bool enabled = !string.Equals((string?)r.Attribute("enabled"), "false", StringComparison.OrdinalIgnoreCase);
                if (!enabled) return false;

                string? name = (string?)r.Attribute("name");
                if (string.Equals(name, "CertFlow HTTP to HTTPS", StringComparison.OrdinalIgnoreCase))
                    return true;

                bool checksHttpsOff = r.Element("conditions")?.Elements("add")
                    .Any(c => string.Equals((string?)c.Attribute("input"), "{HTTPS}", StringComparison.OrdinalIgnoreCase) &&
                              string.Equals((string?)c.Attribute("pattern"), "off", StringComparison.OrdinalIgnoreCase)) == true;
                bool redirects = string.Equals((string?)r.Element("action")?.Attribute("type"), "Redirect", StringComparison.OrdinalIgnoreCase);
                return checksHttpsOff && redirects;
            });
        }
        catch
        {
            return false;
        }
    }

    public Task<bool> SetHttpsRedirectAsync(long siteId, bool enable, CancellationToken cancellationToken = default)
    {
        string? webRoot = GetWebsitePhysicalPath(siteId);
        if (string.IsNullOrWhiteSpace(webRoot)) return Task.FromResult(false);

        if (!Directory.Exists(webRoot))
        {
            try { Directory.CreateDirectory(webRoot); } catch { return Task.FromResult(false); }
        }

        string webConfigPath = Path.Combine(webRoot, "web.config");

        try
        {
            XDocument doc;
            if (File.Exists(webConfigPath))
            {
                try
                {
                    doc = XDocument.Load(webConfigPath);
                }
                catch
                {
                    // Do not overwrite an existing malformed web.config with an empty document
                    return Task.FromResult(false);
                }
            }
            else
            {
                doc = new XDocument(new XElement("configuration", new XElement("system.webServer")));
            }

            var configuration = doc.Element("configuration");
            if (configuration == null)
            {
                configuration = new XElement("configuration");
                doc.Add(configuration);
            }

            var webServer = configuration.Element("system.webServer");
            if (webServer == null)
            {
                webServer = new XElement("system.webServer");
                configuration.Add(webServer);
            }

            var rewrite = webServer.Element("rewrite");
            if (enable)
            {
                if (rewrite == null)
                {
                    rewrite = new XElement("rewrite");
                    webServer.Add(rewrite);
                }

                var rules = rewrite.Element("rules");
                if (rules == null)
                {
                    rules = new XElement("rules");
                    rewrite.Add(rules);
                }

                var existingRule = rules.Elements("rule")
                    .FirstOrDefault(r => (string?)r.Attribute("name") == "CertFlow HTTP to HTTPS");

                if (existingRule == null)
                {
                    var ruleElement = new XElement("rule",
                        new XAttribute("name", "CertFlow HTTP to HTTPS"),
                        new XAttribute("stopProcessing", "true"),
                        new XElement("match", new XAttribute("url", "(.*)")),
                        new XElement("conditions",
                            new XElement("add",
                                new XAttribute("input", "{HTTPS}"),
                                new XAttribute("pattern", "off"),
                                new XAttribute("ignoreCase", "true"))),
                        new XElement("action",
                            new XAttribute("type", "Redirect"),
                            new XAttribute("url", "https://{HTTP_HOST}/{R:1}"),
                            new XAttribute("redirectType", "Permanent")));

                    rules.Add(ruleElement);
                }
            }
            else
            {
                if (rewrite != null)
                {
                    var rules = rewrite.Element("rules");
                    if (rules != null)
                    {
                        var ruleToRemove = rules.Elements("rule")
                            .FirstOrDefault(r => (string?)r.Attribute("name") == "CertFlow HTTP to HTTPS");
                        ruleToRemove?.Remove();
                    }
                }
            }

            doc.Save(webConfigPath);
            return Task.FromResult(true);
        }
        catch
        {
            return Task.FromResult(false);
        }
    }

    public static (string Ip, int? Port, string Host) ParseBindingInfo(string bindingInfo, string protocol)
    {
        if (string.IsNullOrEmpty(bindingInfo))
        {
            return ("*", null, string.Empty);
        }

        // Handle bracketed IPv6 bindings such as "[::1]:443:example.com" or "[2001:db8::1]:80:"
        if (bindingInfo.StartsWith('['))
        {
            int closeBracket = bindingInfo.IndexOf(']');
            if (closeBracket > 0)
            {
                string ip = bindingInfo[..(closeBracket + 1)];
                string rest = closeBracket + 1 < bindingInfo.Length ? bindingInfo[(closeBracket + 1)..] : string.Empty;
                if (rest.StartsWith(':'))
                {
                    string[] restParts = rest[1..].Split(':', 2);
                    int? port = int.TryParse(restParts[0], out int p) ? p : null;
                    string host = restParts.Length > 1 ? restParts[1] : string.Empty;
                    return (ip, port, host);
                }
                return (ip, null, string.Empty);
            }
        }

        string[] parts = bindingInfo.Split(':', 3);
        string parsedIp = parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]) ? parts[0] : "*";
        int? parsedPort = parts.Length > 1 && int.TryParse(parts[1], out int prt) ? prt : null;
        string parsedHost = parts.Length > 2 ? parts[2] : string.Empty;
        return (parsedIp, parsedPort, parsedHost);
    }
}
