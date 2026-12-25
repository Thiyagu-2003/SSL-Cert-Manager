# Changelog

All notable changes to **CertFlow** are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
