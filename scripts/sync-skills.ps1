#Requires -Version 7.0
# Keep project-specific skills outside installed/. Never replace an existing skill.
$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot) '.internal/.skills'
$installed = Join-Path $root 'installed'
$codex = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
$index = [System.Collections.Generic.List[string]]::new()
$added = [System.Collections.Generic.List[string]]::new()

function Assert-LocalFolder([string]$Path) {
    $directory = [IO.Directory]::CreateDirectory($Path)
    if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Unexpected link at $Path"
    }
}

function Copy-SkillResources([string]$Source, [string]$Destination) {
    Assert-LocalFolder $Destination
    foreach ($entry in [IO.DirectoryInfo]::new($Source).EnumerateFileSystemInfos()) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($entry.Name -match '^(\.git|\.venv|node_modules|__pycache__|\.env(\..*)?|\.npmrc|\.pypirc|\.netrc|credentials\.json|token\.json)$|\.(pyc|key|pem|pfx|p12|dat)$') { continue }
        $path = Join-Path $Destination $entry.Name
        if ($entry -is [IO.DirectoryInfo]) {
            Copy-SkillResources $entry.FullName $path
        } elseif ($entry.Name -ne 'SKILL.md') {
            [IO.File]::Copy($entry.FullName, $path, $false)
        }
    }
}

function Import-SkillGroup([string]$Source, [string]$Group, [string[]]$Names) {
    if (!(Test-Path -LiteralPath $Source -PathType Container)) { return }
    $groupFolder = Join-Path $installed $Group
    Assert-LocalFolder $groupFolder
    foreach ($skill in Get-ChildItem -LiteralPath $Source -Directory | Sort-Object Name) {
        if ($Names -and $skill.Name -notin $Names) { continue }
        if ($skill.LinkType) { continue }
        $definition = Join-Path $skill.FullName 'SKILL.md'
        if (!(Test-Path -LiteralPath $definition -PathType Leaf)) { continue }
        if ((Get-Item -LiteralPath $definition).LinkType) { continue }
        $destination = Join-Path $groupFolder $skill.Name
        if (!(Test-Path -LiteralPath $destination)) {
            # Publish a complete directory only after all of its resources have been copied.
            $staging = Join-Path $installed ('.pending-' + [guid]::NewGuid().ToString('N'))
            Copy-SkillResources $skill.FullName $staging
            [IO.File]::Copy($definition, (Join-Path $staging 'SKILL.md'), $false)
            foreach ($path in @($staging, $destination)) {
                if (![IO.Path]::GetFullPath($path).StartsWith($installed + '\', [StringComparison]::OrdinalIgnoreCase)) {
                    throw 'Skill destination outside installed folder.'
                }
            }
            [IO.Directory]::Move($staging, $destination)
            $added.Add("$Group/$($skill.Name)")
        }
        if (!(Test-Path -LiteralPath (Join-Path $destination 'SKILL.md') -PathType Leaf)) {
            Write-Warning "Skipped occupied folder $destination"
            continue
        }
        $index.Add("- [$Group/$($skill.Name)]($Group/$($skill.Name)/SKILL.md)")
    }
}

Assert-LocalFolder $root
Assert-LocalFolder $installed
Import-SkillGroup (Join-Path $HOME '.agents/skills') 'user'
Import-SkillGroup (Join-Path $codex 'skills/.system') 'system' @('imagegen', 'openai-docs', 'skill-creator', 'skill-installer')
Import-SkillGroup (Join-Path $codex 'skills') 'codex'

# Only use the providers present in the Aura agent's skill catalog.
$providers = [ordered]@{
    'openai-bundled' = @('computer-use', 'visualize')
    'openai-curated-remote' = @(
        'audiogen', 'codex-security', 'figma', 'google-drive', 'notion', 'pages',
        'plugin-management', 'redis-development', 'samautomation-workflows',
        'sites', 'supabase', 'video-tool', 'work-pets', 'write-like-me'
    )
    'openai-primary-runtime' = @('documents', 'pdf', 'presentations', 'spreadsheets', 'template-creator')
    'postman' = @('postman')
}
foreach ($provider in $providers.Keys) {
    foreach ($plugin in $providers[$provider]) {
        $cache = Join-Path $codex "plugins/cache/$provider/$plugin"
        if (!(Test-Path -LiteralPath $cache -PathType Container)) { continue }
        $version = Get-ChildItem -LiteralPath $cache -Directory |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'skills') -PathType Container } |
            Sort-Object LastWriteTimeUtc -Descending |
            Select-Object -First 1
        if ($version) { Import-SkillGroup (Join-Path $version.FullName 'skills') $plugin }
    }
}

$catalog = Join-Path $installed 'INDEX.md'
$content = "# Local Aura skills ($($index.Count))`n`n" + ($index -join "`n") + "`n"
if (!(Test-Path -LiteralPath $catalog) -or [IO.File]::ReadAllText($catalog) -ne $content) {
    if ((Test-Path -LiteralPath $catalog) -and (Get-Item -LiteralPath $catalog).LinkType) { throw 'Unexpected index link.' }
    [IO.File]::WriteAllText($catalog, $content)
}
Write-Output "Skills indexed: $($index.Count). Added: $($added.Count)."

