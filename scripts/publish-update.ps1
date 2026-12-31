#Requires -Version 7.0
<#
.SYNOPSIS
Leaves the current source ready in dist/Aura-update. Aura offers it in its top bar.
.DESCRIPTION
It does not touch the copy that is installed in dist/Aura, so it can run while music plays.
AuraEngine.dll comes from the last run of build.ps1.
.PARAMETER Release
Keeps the exact version of the project, for the copy that is published.
#>
param([switch] $Release)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$staging = Join-Path $artifacts 'staging'
$update = Join-Path $root 'dist\Aura-update'

# Aura only offers a higher version. A second build of the one that is installed raises the last number.
[xml]$project = Get-Content (Join-Path $root 'src\Aura\Aura.csproj') -Raw
$version = [version]"$($project.SelectSingleNode('//Version').InnerText).0"
$installed = Join-Path $root 'dist\Aura\Aura.exe'
if (-not $Release -and (Test-Path $installed)) {
    $current = [version](Get-Item $installed).VersionInfo.FileVersion
    if ($current.ToString(3) -eq $version.ToString(3)) { $version = [version]"$($version.ToString(3)).$($current.Revision + 1)" }
}

dotnet publish (Join-Path $root 'src\Aura\Aura.csproj') -c Release -o $staging --artifacts-path (Join-Path $artifacts 'obj') --configfile (Join-Path $root 'src\NuGet.Config') "-p:FileVersion=$version" "-p:AssemblyVersion=$version" --nologo -v q
if ($LASTEXITCODE) { throw 'Aura could not be built.' }
& (Join-Path $PSScriptRoot 'precompile.ps1') -Assembly (Join-Path $artifacts 'obj\bin\Aura\release\Aura.dll') -Destination (Join-Path $staging 'Aura.dll') | Out-Null

# Aura looks for its .exe with the new version, so it goes last.
New-Item -ItemType Directory -Force $update | Out-Null
$offer = Join-Path $update 'Aura.exe'
if (Test-Path $offer) { Remove-Item $offer -Confirm:$false }
foreach ($name in 'Aura.dll', 'Aura.deps.json', 'Aura.runtimeconfig.json', 'AuraEngine.dll', 'Aura.exe') {
    Copy-Item (Join-Path $staging $name) $update -Force
}
Write-Host "Ready: $((Get-Item $offer).VersionInfo.FileVersion) in $update"
