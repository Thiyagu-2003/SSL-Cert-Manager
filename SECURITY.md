# Security Policy

## Supported Versions

| Version | Supported |
| :--- | :--- |
| `2.2.x` | ✅ Supported |
| `2.1.x` | ⚠️ Security fixes backported to latest `2.2.x` |
| `< 2.1` | ❌ End of life |

## Reporting a Vulnerability

Please **do not** report security vulnerabilities through public GitHub issues.

If you discover a vulnerability in CertFlow (such as IPC ACL bypasses, private key exposure, ACME challenge injection, Schannel policy regressions, or vault encryption issues), please report it privately via **GitHub Security Advisories**:

1. Go to the **Security** tab of [`Thiyagu-2003/SSL-Cert-Manager`](https://github.com/Thiyagu-2003/SSL-Cert-Manager/security).
2. Click **Report a vulnerability** and provide:
   - Affected version and Windows/IIS environment.
   - Steps to reproduce or a proof-of-concept.
   - Potential impact and suggested remediation (if known).

You should receive an acknowledgment within 72 hours. Once verified and patched, a new release and updated `SHA256SUMS.txt` will be published.

## Security Design Highlights

- **IPC Access Control**: Named Pipe (`\\.\pipe\CertManager.Ipc`) enforces Windows ACLs restricted to `BUILTIN\Administrators`.
- **Secret Masking**: API keys, Bearer tokens, and SMTP passwords are redacted from logs, notifications, and UI error cards.
- **Encrypted Vault Backups**: `.vault` exports use AES-256-GCM authenticated encryption with PBKDF2 (100,000 SHA-256 iterations) and per-export random salts.
- **Binary Verification**: Every GitHub Release includes a `SHA256SUMS.txt` checksum file for verifying `CertFlow.exe` before execution.
