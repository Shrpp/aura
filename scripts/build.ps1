#Requires -Version 7.0
<#
.SYNOPSIS
Builds Aura into dist/Aura.
.PARAMETER Test
Also runs the offline checks. They never open your account or play music.
#>
param([switch]$Test)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$engineOutput = Join-Path $artifacts 'engine'
$dist = Join-Path $root 'dist\Aura'
$nugetConfig = Join-Path $root 'src\NuGet.Config'

function Assert-Success([string]$Message) {
    if ($LASTEXITCODE) { throw $Message }
}

New-Item -ItemType Directory -Force $dist, $engineOutput | Out-Null
$env:Path = "$env:LOCALAPPDATA\Programs\Blood\bin;$env:LOCALAPPDATA\Programs\Blood-LLVM-22.1.8\bin;$env:Path"

Write-Host 'Engine (Blood)'
Push-Location (Join-Path $root 'src\engine')
try {
    blood check
    Assert-Success 'blood check failed.'
    blood test
    Assert-Success 'blood test failed.'
    blood build aura --emit cdylib --emit-header (Join-Path $engineOutput 'aura_engine.h') -o (Join-Path $engineOutput 'AuraEngine.dll')
    Assert-Success 'AuraEngine.dll could not be built.'
}
finally {
    Pop-Location
}

if ($Test) {
    Write-Host 'Tests'
    $testApp = Join-Path $artifacts 'tests'
    $results = Join-Path $artifacts ('test-results\' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    dotnet build (Join-Path $root 'tests\Aura.Tests\Aura.Tests.csproj') -c Release -o $testApp --artifacts-path (Join-Path $artifacts 'obj') --configfile $nugetConfig --nologo -v q
    Assert-Success 'The tests could not be built.'
    & (Join-Path $testApp 'Aura.Tests.exe') $results
    Assert-Success "Tests failed. See $results\error.txt"
    Write-Host "$(@(Get-Content (Join-Path $results 'report.txt')).Where({ $_ -like 'OK*' }).Count) checks passed. Report: $results"
}

Write-Host 'App (.NET)'
dotnet publish (Join-Path $root 'src\Aura\Aura.csproj') -c Release -o $dist --artifacts-path (Join-Path $artifacts 'obj') --configfile $nugetConfig --nologo -v q
Assert-Success 'Aura could not be built. Close the copy that runs from dist and try again.'
& (Join-Path $PSScriptRoot 'precompile.ps1') -Assembly (Join-Path $artifacts 'obj\bin\Aura\release\Aura.dll') -Destination (Join-Path $dist 'Aura.dll') | Out-Null
Write-Host "Ready: $dist\Aura.exe"
