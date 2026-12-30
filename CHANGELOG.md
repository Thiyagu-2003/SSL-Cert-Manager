# Changelog

All notable changes to **CertFlow** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.2.1] - 2026-12-30

### Security
- Replaced hardcoded vault backup passphrase and stub payload with a CSPRNG recovery passphrase and full certificate, profile, and notification serialization.
- Removed `CreateNewInstance` right from the `AuthenticatedUsers` Named Pipe ACL and failed closed to `Anonymous` when `WindowsIdentity` is unavailable.
- Kept private keys out of `fullchain.pem` exports, sanitized SMTP headers, redacted Telegram bot tokens in error logs, and neutralized CSV formula injection in exported Activity Logs.
- Neutralized untranslatable/malformed XML overwrites in `web.config` for both URL Rewrite redirects and HSTS headers.

### Fixed
- **SQLite Certificate Persistence**: Fixed untranslatable `string.Equals(..., OrdinalIgnoreCase)` inside EF Core LINQ query in `CertificateIssuanceWorkflow` so issued certificates persist whenever `siteId > 0`, link to HTTPS bindings only, store UTC `NotAfter`, and persist all SAN `CertificateDomain` records.
- **Self-Signed Key Algorithms & Renewal**: Honored `ES256`, `ES384`, `RS4096`, and `RS256` in self-signed issuance, forwarded `KeyAlgorithm` and `AuthorityId` on renewal, and prevented `IsStaging` from overriding non-Let's Encrypt CAs.
- **IIS HSTS & IPv6 Support**: Implemented real `web.config` HSTS header writer (`ApplyHstsToWebConfig`), added IPv6 binding parsing, normalized URL/port validation in `LiveTlsInspector` and `HttpsHealthChecker`, and preserved `CertificateId` links during binding refreshes.
- **Desktop Stability & Atomic Writes**: Fixed `DashboardViewModel` `IsBusy` auto-start deadlock, added concurrency guard in `WebsitesViewModel.VerifySiteTlsAsync`, included `Profile` in IPC `GetCertificates`, stopped trimming SMTP passwords, fixed toast dispatcher shutdown safety, and made settings writes atomic.
- **Scripts & Reliability**: Aligned `install-service.ps1`/`uninstall-service.ps1` with single-file `CertFlow.exe`, checked `sc.exe` exit codes, fixed `HTTP.sys` shutdown cancellation, and synchronized hook output capture.

### Added
- **End-to-End Integration Tests**: Added `FullSslFlowIntegrationTests` and `AuditRegressionTests` covering self-signed/ACME HTTP-01/DNS-01/multi-CA failover workflows, `web.config` HSTS/rewrite coexistence, live local TLS 1.2/1.3 `SslStream` inspection, renewal hooks, and encrypted vault round-trips (**183 passing tests**).
- **Rebuilt Release Binary**: Fresh self-contained `win-x64` single-file `CertFlow.exe` (74.6 MB) with updated SHA-256 checksum.

## [2.2.0] - 2026-11-18

### Added
- **Multi-CA & Auto-Failover**: Instant switcher for Let's Encrypt, ZeroSSL, Google Trust Services (GTS), BuyPass Go SSL, custom ACME directories, and local dev self-signed certificates with automatic secondary CA failover.
- **Modern Cryptography & Store Pruning**: ECDSA P-256 / P-384 and RSA 2048 / 4096 support with automated cleanup of superseded certificates in `LocalMachine\My`.
- **Windows Schannel TLS Hardener**: 1-click registry optimizer enabling TLS 1.3 & 1.2, disabling SSL 2/3 & TLS 1.0/1.1, and blocking RC4, 3DES, DES, NULL ciphers, and MD5 hashes.
- **Live TLS Handshake Probe**: In-app port 443 SNI diagnostic probe displaying negotiated protocol, cipher suite, trust chain status, HSTS enforcement, and SSL health grade (A+ to F).
- **RDP Auto-Binding**: 1-click binding of renewed certificates to Windows Remote Desktop Services (`RDP-Tcp`) with `NETWORK SERVICE` private key permissions.
- **Expanded Cloud DNS-01**: Added AWS Route 53 and Azure DNS integrations alongside Cloudflare DNS and interactive manual DNS.
- **Post-Renewal Automation Hooks**: Execute PowerShell (`.ps1`), batch (`.bat`/`.cmd`), custom executables, or Windows service restarts with `{Domain}`, `{Thumbprint}`, `{PfxPath}`, and `{Expires}` interpolation.
- **Encrypted Vault Backup**: Portable `.vault` export/import encrypted with AES-256-GCM and PBKDF2 (100,000 SHA-256 iterations).
- **90-Day Renewal Horizon Gantt Chart**: Multi-track fleet schedule visualizing Active (0–60d), ACME ARI (60–76d), Warning (76–87d), and Critical (87–90d) windows.
- **Dedicated Notifications & Alerts Console**: Support for Microsoft Teams, Discord, Slack, Telegram, Pushover, Gotify, Custom Webhooks, and multi-recipient SMTP relay with password show/hide toggle and inline error feedback.

### Fixed
- Resolved all backend, engine, and desktop audit findings with **150 passing automated tests**.
- Fixed Activity Logs toolbar overlap with a responsive 2-tier filter and action layout.
- Fixed textbox input rendering, header reload button overlap, and horizontal scrollbar issues across views.
- Added missing `ModernPrimaryActionBtn`, `FormFieldLabel`, and `ModernTextBox` application resources.
- Restored crisp high-contrast light theme UI across all desktop views.

## [2.1.0] - 2026-11-18

### Added
- **Embedded HTTP.sys Challenge Server**: Kernel-mode listener on `http://+:80/.well-known/acme-challenge/` with dual-path webroot fallback (site folder + `C:\inetpub\wwwroot`).
- **Pre-Flight Domain Readiness Diagnostics**: 1-click check for DNS A/AAAA resolution, public IP match, port 80 reachability, and local HTTP.sys loopback simulation.
- **1-Click HTTPS Redirect**: Toggle standard IIS URL Rewrite HTTP-to-HTTPS redirect rules in `web.config`.
- **Multi-Format Certificate Export**: Export certificates as PFX/PKCS#12, PEM bundles (`crt`, `key`, `fullchain.pem`), or Central Certificate Store (CCS) copies.
- **Team Webhook Alerts**: Initial webhook alerting for Discord, Slack, and Telegram alongside updated `FEATURES.md` documentation.

### Fixed
- Fixed Activity Logs navigation crash caused by missing `BoolToVisConverter` and off-thread UI updates.

## [1.0.0] - 2026-11-16

### Added
- **True Single-File Executable (`CertFlow.exe`)**: 100% self-contained win-x64 binary bundling .NET 8 runtime, native SQLite engine, desktop client, and background engine.
- **Dual-Mode Autonomous Runtime**: Run seamlessly in-process or as a 24/7 Windows Service (`--install-service`, `--service`, `--uninstall-service`).
- **Authenticated Named Pipe IPC**: Length-prefixed `\\.\pipe\CertManager.Ipc` restricted to `BUILTIN\Administrators`.
- **IIS Auto-Discovery & Transactional SNI Binding**: Direct `Microsoft.Web.Administration` integration with automatic rollback on binding failure.
- **ACME HTTP-01 & Cloudflare DNS-01**: Let's Encrypt staging/production, wildcard certificates, and RFC 8484 DoH propagation verification.
- **RFC 8737 ACME Renewal Information (ARI)**: Intelligent renewal windows with SQLite WAL persistence and distributed lease locks.
- **Desktop Experience**: Vector XAML icons, global ACME contact identity, interactive Tutorials & Guides, KPI-stripped Activity Logs, and rolling file logger.
