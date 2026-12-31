# Contributing to Aura

## Setting up

You need Windows x64, PowerShell 7, the .NET 10 SDK, Blood 0.0.26, LLVM, the C++ build tools and the Windows SDK.

```powershell
.\scripts\build.ps1          # builds into dist\Aura
.\scripts\build.ps1 -Test    # also runs the tests
```

First close any copy of Aura running from `dist`. Do not open two copies at once: they share the Windows profile and the receiver.

To try a change without closing Aura, run `.\scripts\publish-update.ps1`. It leaves the version in `dist/Aura-update`, and Aura shows **Update** in the top bar.

`.\scripts\setup.ps1 -Output artifacts\setup\out` creates `AuraSetup.exe` from `dist/Aura-update`. Only the maintainer can sign and publish versions, with `scripts/release.ps1`.

## Tests

They use simulated replies and a temporary profile. They never open your account or play music. Each run leaves a report and screenshots in `artifacts/test-results`, and lists every check that failed.

A change in behaviour needs its test in `tests/Aura.Tests`. Always separate what was simulated from what was checked with a real account.

## Style

- Code, comments, file names, tests and documentation in English.
- Every visible text goes in `Translate("…")` in English and needs its version in every table of `src/Aura/UI/*Texts.cs`. The tests report any that is missing.
- Full names, and comments that explain why.
- One feature per file: `Services` hold state and never draw, `Screens` draw one page or panel each, and `MainWindow` only joins them. The [code map](docs/architecture.md) says where everything is.
- No NuGet packages.
- Format with `dotnet tool restore` the first time and then `dotnet csharpier format .`

The banner of the README is drawn by the app's own code. After changing the logo, run `Aura.Tests.exe --banner=docs/images/banner.png`, copy the `Aura.ico` that the tests leave in their results to `src/Aura/Assets`, and change the number in `PinnedIcon.FileName` so that pinned icons change too.

## Describing changes

Say in every change: what was asked, what changed, how it was checked and what is still untested. Agents follow [AGENTS.md](AGENTS.md).

## What never to include

Keys, tokens, account data, the contents of `%LOCALAPPDATA%\AuraMusic` or Soloist files. Screenshots must use test data.

By contributing you agree that your work is published under the [MIT license](LICENSE.md).
