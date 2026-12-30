# Security

## Supported versions

Only the latest version receives fixes.

## Reporting a vulnerability

Do not open a public issue if the flaw could put someone at risk. On GitHub, use **Security → Report a vulnerability** in the Aura repository, if available. You can also write privately to the person who gave you the app.

Say which version you use, the steps to reproduce the problem and what an attacker would gain. **Do not send** keys, tokens, the contents of `%LOCALAPPDATA%\AuraMusic` or screenshots with your account data.

One person maintains Aura in their spare time, so there is no guaranteed response time.

## How Aura protects your data

- **Sign-in.** OAuth with PKCE, without a Client Secret. Aura never sees your password.
- **Credentials.** Encrypted with DPAPI for your Windows user.
- **Soloist.** Aura checks that the program is signed by Spotify before opening it. The key goes through standard input, so that it does not appear in the process list or in logs.
- **Network.** The sign-in callback and Soloist's control only listen on `127.0.0.1`.

## Known risks

- Soloist does not protect its local connection with a password. Another program on your PC could control the music while Aura is open.
- DPAPI does not protect against a malicious program running under your own Windows account.
- `Aura.exe` has no paid certificate, so Windows may show a warning the first time. Download it only from the link its author gives you.
