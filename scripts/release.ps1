#Requires -Version 7.0
<#
.SYNOPSIS
Packs and signs the version in dist/Aura-update, and publishes it only with -Publish.
.DESCRIPTION
First use:
  1. Run release.ps1 -NewKey. It prints the public key.
  2. In src/Aura/Infrastructure/UpdateFeed.cs, set PublicKey and
     Address = "https://github.com/<owner>/<repository>/releases/latest/download/".
Each version: publish-update.ps1 -Release, then release.ps1 to look at it, and release.ps1 -Publish to
send it. It leaves three files:
  AuraSetup.exe  For people. Installs Aura with its own .NET.
  Aura.zip       For the copies that are already installed, which only change the app.
  aura.json      Version and signature of Aura.zip.

The private key is encrypted for this Windows user and never leaves this PC. Without it, installed
copies reject new versions, so -BackupKey saves a copy protected with a password.
.PARAMETER Repository
GitHub repository of the downloads, as owner/name. Its main branch must already have the source
of the version, because the tag goes there.
.PARAMETER NotesFile
Text that people read on the page of the version.
#>
param(
    [switch] $NewKey,
    [string] $BackupKey,
    [switch] $Publish,
    [string] $Repository,
    [string] $NotesFile,
    [string] $KeyFile = (Join-Path $env:LOCALAPPDATA 'AuraPublisher\signing.dat'),
    [string] $Output
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$update = Join-Path $root 'dist\Aura-update'
$currentUser = [Security.Cryptography.DataProtectionScope]::CurrentUser

function Open-SigningKey {
    if (-not (Test-Path $KeyFile)) { throw 'There is no signing key. Run release.ps1 -NewKey first.' }
    $signingKey = [Security.Cryptography.ECDsa]::Create()
    $private = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyFile), $null, $currentUser)
    $signingKey.ImportPkcs8PrivateKey($private, [ref] $null)
    $signingKey
}

if ($NewKey) {
    # Replacing it would leave every installed copy without updates.
    if (Test-Path $KeyFile) { throw "There is already a key in $KeyFile." }
    $created = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'))
    New-Item -ItemType Directory -Force (Split-Path $KeyFile) | Out-Null
    [IO.File]::WriteAllBytes($KeyFile, [Security.Cryptography.ProtectedData]::Protect($created.ExportPkcs8PrivateKey(), $null, $currentUser))
    Write-Host "Public key: $([Convert]::ToBase64String($created.ExportSubjectPublicKeyInfo()))"
    return
}

if ($BackupKey) {
    if (Test-Path $BackupKey) { throw "$BackupKey already exists." }
    $password = Read-Host 'Password for the copy' -AsSecureString | ConvertFrom-SecureString -AsPlainText
    if ($password.Length -lt 12) { throw 'Use at least 12 characters.' }
    $protection = [Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
    $copy = (Open-SigningKey).ExportEncryptedPkcs8PrivateKeyPem($password.ToCharArray(), $protection)
    Set-Content $BackupKey $copy
    Write-Host "Saved in $BackupKey. Keep it away from the repository."
    return
}

if ($Publish) {
    if (-not $Repository) { throw 'Say where with -Repository owner/name.' }
    if (-not $NotesFile) { throw 'Say what is new with -NotesFile.' }
    # People must be able to read the source of what they install. GitHub is asked directly,
    # because the local copy of its branch can be old.
    $commit = git -C $root rev-parse HEAD
    $published = gh api "repos/$Repository/commits/main" --jq .sha
    if ($LASTEXITCODE -or $commit -ne $published) { throw 'This commit is not the main branch of GitHub.' }
    if (git -C $root status --porcelain) { throw 'There are changes without a commit.' }
    # Otherwise dist/Aura-update could hold an earlier build with the same version.
    & (Join-Path $PSScriptRoot 'publish-update.ps1') -Release
}

$program = Join-Path $update 'Aura.exe'
if (-not (Test-Path $program)) { throw 'Run publish-update.ps1 first.' }
$version = (Get-Item $program).VersionInfo.FileVersion
$short = ([version] $version).ToString(3)
$report = Join-Path $root "docs\verification\history\$short.txt"
if (-not (Test-Path $report)) { throw "There is no test report for $short." }

if (-not $Output) { $Output = Join-Path $root "artifacts\release\$short" }
$content = Join-Path $Output 'content'
if (Test-Path $content) { Remove-Item $content -Recurse -Confirm:$false }
New-Item -ItemType Directory -Force (Join-Path $content 'Aura'), (Join-Path $content 'docs') | Out-Null
foreach ($name in 'Aura.exe', 'Aura.dll', 'Aura.deps.json', 'Aura.runtimeconfig.json', 'AuraEngine.dll') {
    Copy-Item (Join-Path $update $name) (Join-Path $content 'Aura')
}
# The licenses must travel with the app.
foreach ($name in 'LICENSE.md', 'THIRD-PARTY.md', 'TERMS.md', 'PRIVACY.md', 'SECURITY.md', 'src\Aura\Assets\Fonts\OFL.txt') {
    Copy-Item (Join-Path $root $name) $content
}
Copy-Item (Join-Path $root 'docs\install.md') (Join-Path $content 'docs')

$package = Join-Path $Output 'Aura.zip'
Compress-Archive (Join-Path $content '*') $package -Force
$hash = (Get-FileHash $package -Algorithm SHA256).Hash
# The same text as UpdateFeed.GetSignedText.
$text = [Text.Encoding]::UTF8.GetBytes("Aura/update/1`n$version`n$hash")
$signature = (Open-SigningKey).SignData($text, [Security.Cryptography.HashAlgorithmName]::SHA256)
$description = Join-Path $Output 'aura.json'
[ordered]@{ version = $version; sha256 = $hash; signature = [Convert]::ToBase64String($signature) } |
    ConvertTo-Json | Set-Content $description
& (Join-Path $PSScriptRoot 'setup.ps1') -Output $Output
Write-Host "Packed: $short in $Output"

if ($Publish) {
    gh release create "v$short" --target $commit (Join-Path $Output 'AuraSetup.exe') $package $description --repo $Repository --title "Aura $short" --notes-file $NotesFile
    if ($LASTEXITCODE) { throw 'GitHub did not accept the version.' }
}
