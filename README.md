<div align="center">

  <a href="https://thiyagu-2003.github.io/SSL-Cert-Manager/">
    <img src="docs/assets/og-preview.jpg" alt="CertFlow — Autonomous SSL/TLS Lifecycle & IIS Automation for Windows" width="840" />
  </a>

  <br/><br/>

  # CertFlow

  **Autonomous SSL/TLS lifecycle, IIS automation, and TLS hardening for Windows — packaged in a single self-contained executable.**

  <p>
    <a href="https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases/tag/v2.2.1"><img src="https://img.shields.io/github/v/release/Thiyagu-2003/SSL-Cert-Manager?style=flat-square&color=0284C7&label=release" alt="Latest Release" /></a>
    <a href="https://thiyagu-2003.github.io/SSL-Cert-Manager/"><img src="https://img.shields.io/badge/website-live-0EA5E9?style=flat-square" alt="Live Website" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-Apache%202.0-2563EB?style=flat-square" alt="License: Apache 2.0" /></a>
    <img src="https://img.shields.io/badge/.NET-8.0%20LTS-0F172A?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 8.0 LTS" />
    <img src="https://img.shields.io/badge/platform-Windows%2010%2F11%20%7C%20Server-0078D6?style=flat-square&logo=windows&logoColor=white" alt="Platform: Windows" />
    <a href="tests/"><img src="https://img.shields.io/badge/tests-183%20passing-16A34A?style=flat-square" alt="183 Unit Tests Passing" /></a>
  </p>

  <p>
    <a href="https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.2.1/dist/CertFlow/CertFlow.exe"><strong>Download CertFlow.exe (v2.2.1)</strong></a>
    &nbsp;&middot;&nbsp;
    <a href="https://thiyagu-2003.github.io/SSL-Cert-Manager/">Website</a>
    &nbsp;&middot;&nbsp;
    <a href="FEATURES.md">Features</a>
    &nbsp;&middot;&nbsp;
    <a href="CHANGELOG.md">Changelog</a>
    &nbsp;&middot;&nbsp;
    <a href="https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases">Releases</a>
    &nbsp;&middot;&nbsp;
    <a href="SECURITY.md">Security</a>
  </p>

</div>

---

**CertFlow** replaces fragile PowerShell scripts and bloated multi-component certificate agents with a clean WPF desktop console and an autonomous 24/7 Windows Service inside a **single ~74.6 MB executable** — no .NET runtime prerequisite, no external database, and no installer wizard.

> **v2.2.1 highlights:** Full security & reliability audit (40+ fixes), real `web.config` HSTS writer, fixed SQLite certificate persistence for IIS-bound sites, ECDSA/RS4096 self-signed key support, hardened IPC/exports/vault backup (CSPRNG passphrase), and **183 passing unit & end-to-end integration tests**.

---

## Contents

- [Capabilities](#capabilities)
- [Supported Ecosystem](#supported-ecosystem)
- [Quick Start](#quick-start)
- [Releases & Verification](#releases--verification)
- [Architecture](#architecture)
- [CLI Reference](#cli-reference)
- [Building from Source](#building-from-source)
- [Security](#security)
- [License](#license)

---

## Capabilities

| Area | What CertFlow Provides |
| :--- | :--- |
| **Embedded HTTP.sys Engine** | Kernel-mode listener on `http://+:80/.well-known/acme-challenge/` with dual-path webroot fallback (site folder + `C:\inetpub\wwwroot`). Answers ACME probes even if the IIS site is stopped or bound to a non-standard port. |
| **Pre-Flight Readiness** | 1-click non-destructive test checking DNS A/AAAA resolution, public IP match, port 80 reachability, and local HTTP.sys loopback simulation before contacting a CA. |
| **Multi-CA & Auto-Failover** | Switch instantly between Let's Encrypt, ZeroSSL, Google Trust Services, BuyPass, custom ACME endpoints, or local dev self-signed certs — with automatic secondary CA failover on rate limits or downtime. |
| **Modern Cryptography** | ECDSA P-256 (`ES256`), ECDSA P-384 (`ES384`), and RSA 2048/4096 keys, plus automatic pruning of superseded certificates in `LocalMachine\My`. |
| **IIS & RDP Automation** | Auto-discovery, transactional port 443 SNI bindings with automatic rollback, 1-click HTTPS redirect & HSTS in `web.config`, and 1-click Remote Desktop (`RDP-Tcp`) binding with `NETWORK SERVICE` key permissions. |
| **Windows Schannel Hardener** | 1-click registry hardening enabling TLS 1.3 & 1.2, disabling SSL 2/3 & TLS 1.0/1.1, and blocking RC4, 3DES, DES, NULL ciphers, and MD5 hashes. |
| **Live TLS Handshake Probe** | Direct in-app port 443 SNI diagnostic reporting negotiated protocol, cipher suite, trust chain status, HSTS header, and instant health grade (**A+** to **F**). |
| **90-Day Renewal Horizon** | Interactive fleet Gantt schedule mapping Active (`0–60d`), RFC 8737 ACME ARI (`60–76d`), Warning (`76–87d`), and Critical (`87–90d`) windows. |
| **Post-Renewal Hooks** | Run `.ps1`, `.bat`/`.cmd`, custom executables, or Windows service restarts (`FTPSVC`, `W3SVC`, `MSExchangeIS`, etc.) with `{Domain}`, `{Thumbprint}`, `{PfxPath}`, and `{Expires}` variables. |
| **Encrypted Vault Backup** | Portable `.vault` archive of ACME account keys, certificates, webhooks, and policies secured with **AES-256-GCM** and PBKDF2 (`100,000` SHA-256 iterations). |

See [FEATURES.md](FEATURES.md) for the complete 16-section inventory and side-by-side comparison matrix against traditional GUI ACME tools and `win-acme`.

---

## Supported Ecosystem

| Category | Integrations |
| :--- | :--- |
| **Certificate Authorities** | Let's Encrypt (Prod & Staging) &middot; ZeroSSL &middot; Google Trust Services &middot; BuyPass Go SSL &middot; Custom ACME (Smallstep, Vault, AD CS) &middot; Self-Signed |
| **Challenge & DNS-01** | Embedded `HTTP.sys` (HTTP-01) &middot; Cloudflare DNS &middot; AWS Route 53 &middot; Azure DNS &middot; Interactive Manual DNS (with RFC 8484 DoH verification) |
| **Export Formats** | PFX / PKCS#12 &middot; PEM bundle (`crt`, `key`, `fullchain.pem` for Nginx/Apache/Docker/Node) &middot; Windows Central Certificate Store (CCS) |
| **Alert Channels** | Microsoft Teams &middot; Discord &middot; Slack &middot; Telegram &middot; Pushover &middot; Gotify &middot; Generic Webhooks (JSON) &middot; Multi-Recipient SMTP Relay |

---

## Quick Start

### 1. Download & Verify

Download **`CertFlow.exe`** (`win-x64`, self-contained, ~74.6 MB) and verify its SHA-256 checksum before running:

```powershell
Get-FileHash .\CertFlow.exe -Algorithm SHA256
# Expected (v2.2.1): 66EB6DFA81697BE140ED62DD3B26A4D48542088B54FF249269F7E6E4136FF6D6
```

### 2. Choose Runtime Mode

- **Standalone Desktop Mode:** Double-click `CertFlow.exe`. When the Windows Service is not installed, the embedded automation engine starts in-process automatically.
- **24/7 Windows Service Mode** *(requires elevated PowerShell)*:

```powershell
# Register and start the background Windows Service
.\CertFlow.exe --install-service

# Check service status
Get-Service -Name "CertFlow"

# Open the desktop UI anytime to monitor
.\CertFlow.exe

# Remove the Windows Service
.\CertFlow.exe --uninstall-service
```

---

## Releases & Verification

| Version | Date | Binary (`win-x64`) | Checksum (`SHA-256`) | Notes |
| :--- | :--- | :--- | :--- | :--- |
| **`v2.2.1`** *(Latest)* | 2026-12-30 | [CertFlow.exe](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.2.1/dist/CertFlow/CertFlow.exe) (74.6 MB) | [`SHA256SUMS.txt`](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.2.1/dist/CertFlow/SHA256SUMS.txt) &middot; `66EB6DFA...FF6D6` | [Release notes](https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases/tag/v2.2.1) |
| **`v2.2.0`** | 2026-11-18 | [CertFlow.exe](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.2.0/dist/CertFlow/CertFlow.exe) (74.5 MB) | [`SHA256SUMS.txt`](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.2.0/dist/CertFlow/SHA256SUMS.txt) &middot; `AAD6A653...77456` | [Release notes](https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases/tag/v2.2.0) |
| **`v2.1.0`** | 2026-11-18 | [CertFlow.exe](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.1.0/dist/CertFlow/CertFlow.exe) (74.5 MB) | [`SHA256SUMS.txt`](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v2.1.0/dist/CertFlow/SHA256SUMS.txt) &middot; `805584A7...51BA8` | [Release notes](https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases/tag/v2.1.0) |
| **`v1.0.0`** | 2026-11-16 | [CertFlow.exe](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v1.0.0/dist/CertFlow/CertFlow.exe) (74.4 MB) | [`SHA256SUMS.txt`](https://github.com/Thiyagu-2003/SSL-Cert-Manager/raw/refs/tags/v1.0.0/dist/CertFlow/SHA256SUMS.txt) &middot; `E90EB3C7...61073` | [Release notes](https://github.com/Thiyagu-2003/SSL-Cert-Manager/releases/tag/v1.0.0) |

Full history is available in [CHANGELOG.md](CHANGELOG.md).

---

## Architecture

CertFlow follows **Clean Architecture** across eight focused .NET 8 assemblies, decoupling the WPF interface from the autonomous engine via an ACL-protected Windows Named Pipe:

```mermaid
flowchart TB
  UI["CertFlow Desktop Client<br/>WPF / MVVM &bull; ClearType &bull; Vector Icons"]
  IPC["Authenticated Named Pipe IPC<br/>\\\\.\\pipe\\CertManager.Ipc &bull; Administrators ACL"]
  HOST["Core Automation Host<br/>Windows Service (--service) or In-Process Controller"]

  UI <--> IPC <--> HOST

  subgraph CORE["Core Modules"]
    direction LR
    APP["Application Workflows<br/>Renewal &bull; ARI &bull; Pre-Flight &bull; TLS Probe"]
    DB["SQLite (WAL Mode)<br/>Lease Locks &bull; Audit Log &bull; Vault Export"]
    INT["Integrations<br/>IIS &bull; HTTP.sys &bull; RDP &bull; Schannel &bull; DNS &bull; Alerts"]
  end

  HOST --> APP
  HOST --> DB
  HOST --> INT
```

---

## CLI Reference

| Command / Flag | Description |
| :--- | :--- |
| *(none)* | Launches the CertFlow desktop interface. |
| `--service` | Runs the headless background engine (invoked by Windows Service Control Manager). |
| `--install-service` | Registers `CertFlow` as an Automatic-start Windows Service via `sc.exe`. |
| `--uninstall-service` | Gracefully stops and removes the `CertFlow` Windows Service registration. |
| `--help` / `-h` | Displays command-line usage information and exits. |

---

## Building from Source

<details>
<summary><strong>Prerequisites, test suite, and single-file publish commands</strong></summary>

### Prerequisites
- Windows 10 / 11 or Windows Server 2016+
- [.NET 8.0 SDK (LTS)](https://dotnet.microsoft.com/download/dotnet/8.0)
- Microsoft IIS (only required for live binding integration tests; unit tests run standalone)

### Clone, Build & Test

```powershell
git clone https://github.com/Thiyagu-2003/SSL-Cert-Manager.git
cd SSL-Cert-Manager

dotnet build
dotnet test   # 183 passing xUnit tests
```

### Publish Self-Contained Single EXE

```powershell
dotnet publish src/CertManager.Desktop/CertManager.Desktop.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:IncludeAllContentForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -o ./dist/CertFlow/

powershell -ExecutionPolicy Bypass -File "scripts/generate-checksums.ps1"
```

### Project Layout

```text
SSL-Cert-Manager/
├── .github/                            # Issue & PR templates
├── src/
│   ├── CertManager.Core/               # Domain models, enums, IDN normalizer, interfaces
│   ├── CertManager.Application/        # Workflows (renewal, discovery, pre-flight, probes)
│   ├── CertManager.Infrastructure/     # SQLite WAL, Named Pipe IPC, Schannel, Vault, Alerts
│   ├── CertManager.Acme/               # RFC 8555 ACME client, ARI (RFC 8737), HTTP.sys
│   ├── CertManager.Integrations.Iis/   # Microsoft.Web.Administration bindings & rollback
│   ├── CertManager.Integrations.Dns/   # Cloudflare, AWS Route 53, Azure DNS, DoH, manual
│   ├── CertManager.Service/            # Background worker service, scheduler, IPC server
│   └── CertManager.Desktop/            # WPF desktop client (MVVM), 90-day Gantt, assets
├── tests/CertManager.UnitTests/        # xUnit test suite (183 passing tests)
├── docs/                               # GitHub Pages product website & plans
├── dist/CertFlow/                      # Compiled single-file binary & SHA256SUMS.txt
├── scripts/                            # Checksum, icon, and service helper scripts
├── CHANGELOG.md                        # Release history (v1.0.0 – v2.2.1)
├── FEATURES.md                         # Complete feature inventory & comparison matrix
├── SECURITY.md                         # Vulnerability reporting & security model
└── README.md
```

</details>

---

## Security

- **Least-Privilege IPC:** Named Pipe access is restricted via Windows ACLs to `BUILTIN\Administrators`.
- **Zero Secret Leakage:** API tokens, private keys, and SMTP passwords are masked across logs, notifications, and UI error states.
- **Authenticated Encryption:** Vault backups use AES-256-GCM with PBKDF2 (`100,000` SHA-256 iterations) and per-export random salts.
- **Non-Destructive Defaults:** IIS discovery is read-only; ACME challenge tokens and DNS TXT records are cleaned up immediately after authorization.
- **Idempotent Renewals:** Distributed SQLite lease locks (`renew:cert:{id}`) prevent duplicate concurrent renewals.

To report a vulnerability privately, see [SECURITY.md](SECURITY.md).

---

## License

Licensed under the **Apache License 2.0** — see [LICENSE](LICENSE) for full details.

<div align="center">
  <sub>Maintained by <a href="https://github.com/Thiyagu-2003">Thiyagu-2003</a> &middot; <a href="https://thiyagu-2003.github.io/SSL-Cert-Manager/">Product Website</a> &middot; <a href="https://github.com/Thiyagu-2003/SSL-Cert-Manager/issues">Report an Issue</a></sub>
</div>
