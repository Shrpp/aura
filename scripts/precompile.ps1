#Requires -Version 7.0
<#
.SYNOPSIS
Compiles a .NET assembly in advance, so that Aura does not have to do it each time it opens.
.DESCRIPTION
Uses Crossgen from Microsoft and the .NET that is already installed. The first time it downloads
Crossgen from nuget.org to artifacts/packages.
.PARAMETER Assembly
The DLL as the .NET build leaves it.
.PARAMETER Destination
Where the compiled version goes.
#>
param(
    [Parameter(Mandatory)][string]$Assembly,
    [Parameter(Mandatory)][string]$Destination
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = '10.0.16'
$compiler = Join-Path $root "artifacts\packages\microsoft.netcore.app.crossgen2.win-x64\$version\tools\crossgen2.exe"

if (-not (Test-Path $compiler)) {
    $project = Join-Path $PSScriptRoot 'crossgen\Crossgen.csproj'
    dotnet restore $project --configfile (Join-Path $PSScriptRoot 'crossgen\NuGet.Config') --artifacts-path (Join-Path $root 'artifacts\obj') -v q
    if ($LASTEXITCODE -or -not (Test-Path $compiler)) { throw 'Crossgen could not be downloaded.' }
}

# Any 10.0 version works as a reference. The result also runs on later ones.
$dotnet = Split-Path (Get-Command dotnet).Source
$references = foreach ($name in 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App') {
    $folder = Get-ChildItem (Join-Path $dotnet "shared\$name") -Directory -Filter '10.0.*' |
        Sort-Object { [version]$_.Name } | Select-Object -Last 1
    '-r'
    Join-Path $folder.FullName '*.dll'
}

# Written apart first, so that a failure never leaves half a file in its place.
$compiled = "$Destination.compiled"
& $compiler $Assembly -o $compiled @references --targetos windows --targetarch x64 -O
if ($LASTEXITCODE) { throw 'The assembly could not be compiled in advance.' }
Move-Item $compiled $Destination -Force
