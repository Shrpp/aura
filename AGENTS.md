# Instructions for agents

If `.internal/AGENTS.md` exists, read it first and follow it. It holds the maintainer's private rules, the pending work and the changelog, and Git ignores it.

- **Language.** Code, comments, tests and documentation in English. Every visible text goes in `Translate("…")` and needs its version in every table of `src/Aura/UI/*Texts.cs`.
- **Style.** Full names, one statement per line and comments that explain why. One feature per file: `Services` hold state and never draw, `Screens` draw one page or panel each, and `MainWindow` only joins them. See the [code map](docs/architecture.md).
- **Dependencies.** No NuGet packages. Draw text with `DrawText` or `DrawLabel`, never with `Graphics.DrawString`.
- **Tests.** Run `scripts/build.ps1 -Test`. They use simulated replies and a temporary profile, set in `TestProgram.cs`. Never remove it: with the real profile they could change the user's session.
- **Saved data.** Do not rename files or fields in `%LOCALAPPDATA%\AuraMusic` without migrating them. If what Aura stores or sends changes, update [PRIVACY.md](PRIVACY.md).
- **Spotify.** Keep the sign-in with PKCE, the DPAPI protection and Soloist limited to `127.0.0.1`. Do not read the `open.spotify.com/embed/` pages, download music or overlap songs.
- **Secrets.** Never include keys, tokens, account data or Soloist files. Screenshots use invented music.
- **Honesty.** Say what was simulated, what was seen on screen and what was checked with a real account.

[CONTRIBUTING.md](CONTRIBUTING.md) explains how to build and test.
