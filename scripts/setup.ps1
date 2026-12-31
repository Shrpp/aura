#Requires -Version 7.0
<#
.SYNOPSIS
Creates AuraSetup.exe with the version in dist/Aura-update and the .NET of this PC.
.DESCRIPTION
The setup is a program for the .NET Framework that every Windows 10 and 11 brings, so it opens
without installing anything. It is built with the compiler of the .NET SDK. It only asks Microsoft
which .NET is the latest, because Windows Update does not renew the one that the setup brings.
.PARAMETER Output
Folder for AuraSetup.exe. The intermediate files go to artifacts/setup.
#>
param([Parameter(Mandatory)][string] $Output)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path $root 'artifacts\setup'
$files = Join-Path $work 'files'
$app = Join-Path $files 'app'
$update = Join-Path $root 'dist\Aura-update'
$source = Join-Path $root 'src\Setup'
$shared = Join-Path $root 'src\Aura'
$dotnet = Split-Path (Get-Command dotnet).Source
$version = (Get-Item (Join-Path $update 'Aura.exe')).VersionInfo.FileVersion

if (Test-Path $files) { Remove-Item $files -Recurse -Confirm:$false }
New-Item -ItemType Directory -Force $app, (Join-Path $files 'licenses'), $Output | Out-Null

# The app. From this folder and from app-update, ..\dotnet is the same .NET.
foreach ($name in 'Aura.exe', 'Aura.dll', 'Aura.deps.json', 'Aura.runtimeconfig.json', 'AuraEngine.dll') {
    Copy-Item (Join-Path $update $name) $app
}

# The engine needs this library, and a new Windows may not have it.
$visualStudio = Join-Path $env:ProgramFiles 'Microsoft Visual Studio\*\*\VC\Redist\MSVC\*\x64\Microsoft.VC14*.CRT\vcruntime140.dll'
$library = Get-Item $visualStudio | Sort-Object { $_.VersionInfo.FileVersionRaw } | Select-Object -Last 1
if (-not $library) { throw 'The C++ libraries of Visual Studio were not found.' }
Copy-Item $library $app

# .NET, as Microsoft delivers it.
$desktop = Get-ChildItem (Join-Path $dotnet 'shared\Microsoft.WindowsDesktop.App') -Directory -Filter '10.0.*' |
    Sort-Object { [version] $_.Name } | Select-Object -Last 1
$runtime = $desktop.Name
$latest = (Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json').'latest-runtime'
if ([version] $runtime -lt [version] $latest) { throw "Install .NET $latest first. This PC has $runtime." }
foreach ($folder in "host\fxr\$runtime", "shared\Microsoft.NETCore.App\$runtime", "shared\Microsoft.WindowsDesktop.App\$runtime") {
    $target = Join-Path $files "dotnet\$folder"
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    Copy-Item (Join-Path $dotnet $folder) $target -Recurse
}
Copy-Item (Join-Path $dotnet 'LICENSE.txt'), (Join-Path $dotnet 'ThirdPartyNotices.txt') (Join-Path $files 'dotnet')
foreach ($name in 'LICENSE.md', 'THIRD-PARTY.md', 'TERMS.md', 'PRIVACY.md', 'src\Aura\Assets\Fonts\OFL.txt') {
    Copy-Item (Join-Path $root $name) (Join-Path $files 'licenses')
}

$information = Join-Path $work 'Version.cs'
Set-Content $information @"
[assembly: System.Reflection.AssemblyTitle("Aura Setup")]
[assembly: System.Reflection.AssemblyProduct("Aura")]
[assembly: System.Reflection.AssemblyVersion("$version")]
"@

function Build-Program([string] $File, [string[]] $Extra) {
    $compiler = Get-ChildItem (Join-Path $dotnet 'sdk') -Directory -Filter '10.0.*' |
        Sort-Object { [version] $_.Name } | Select-Object -Last 1
    $framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $references = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.IO.Compression', 'System.IO.Compression.FileSystem' |
        ForEach-Object { "-r:$framework\$_.dll" }
    $fonts = Get-ChildItem (Join-Path $shared 'Assets\Fonts\*.ttf') | ForEach-Object { "-res:$($_.FullName),$($_.Name)" }
    $code = @(Get-ChildItem $source -Filter *.cs | ForEach-Object FullName) + $information
    foreach ($name in 'UI\Artwork.cs', 'UI\Typeface.cs', 'UI\Language.cs', 'UI\SpanishTexts.cs', 'UI\PortugueseTexts.cs', 'UI\FrenchTexts.cs', 'UI\GermanTexts.cs', 'UI\ItalianTexts.cs', 'Infrastructure\RunningCopy.cs', 'Infrastructure\Shortcut.cs') {
        $code += Join-Path $shared $name
    }
    dotnet exec (Join-Path $compiler.FullName 'Roslyn\bincore\csc.dll') -nologo -noconfig -nostdlib+ -target:winexe -platform:x64 `
        -langversion:latest -optimize+ -debug- "-win32icon:$shared\Assets\Aura.ico" "-win32manifest:$source\app.manifest" `
        @references @fonts @Extra "-out:$File" @code | Out-Host
    if ($LASTEXITCODE) { throw "$File could not be built." }
}

# The uninstaller is the same program without the files.
Build-Program (Join-Path $files 'Uninstall.exe')
$package = Join-Path $work 'files.zip'
if (Test-Path $package) { Remove-Item $package -Confirm:$false }
[IO.Compression.ZipFile]::CreateFromDirectory($files, $package, 'SmallestSize', $false)
$setup = Join-Path $Output 'AuraSetup.exe'
Build-Program $setup "-res:$package,files.zip"
Write-Host "Setup: $setup, $([math]::Round((Get-Item $setup).Length / 1MB)) MB, .NET $runtime"
