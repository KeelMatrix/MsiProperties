$ErrorActionPreference = 'Stop'
$validate = Join-Path (Split-Path $PSScriptRoot) 'build/Test-ReleaseState.ps1'
$tag = 'v0.1.0'
$heading = '## [0.1.0] - 2026-01-01'
$notes = '### Added' + "`n`n- Read MSI properties."
$release = "$heading`n`n$notes"
$readme = "## Install`n`ndotnet add package KeelMatrix.MsiProperties --version 0.1.0"

function Assert-Rejected([string] $Name, [string] $Changelog = $release, [string] $Root = $readme, [string] $Packed = $readme, [string] $Ref = $tag) {
    try {
        & $validate -Version '0.1.0' -Tag $Ref -Changelog $Changelog -RootReadme $Root -PackedReadme $Packed
    } catch { return }
    throw "Release validation accepted: $Name."
}

& $validate -Version '0.1.0' -Tag $tag -Changelog "# Changelog`n`n$release`n`n## [Unreleased]`n" -RootReadme $readme -PackedReadme $readme
Assert-Rejected 'wrong tag' -Ref 'v0.1.1'
Assert-Rejected 'wrong tag casing' -Ref 'V0.1.0'
Assert-Rejected 'no version entry' -Changelog "## [Unreleased]`n$notes"
Assert-Rejected 'wrong version entry' -Changelog "## [0.1.1] - 2026-01-01`n$notes"
Assert-Rejected 'wrong date format' -Changelog "## [0.1.0] - 2026-1-01`n$notes"
Assert-Rejected 'invalid date' -Changelog "## [0.1.0] - 2026-02-30`n$notes"
Assert-Rejected 'future date' -Changelog "## [0.1.0] - 9999-12-31`n$notes"
Assert-Rejected 'undated target' -Changelog "## [0.1.0]`n$notes"
Assert-Rejected 'duplicate finalized entries' -Changelog "$release`n`n$release"
Assert-Rejected 'draft before finalized' -Changelog "## [0.1.0] - Planned`n$notes`n`n$release"
Assert-Rejected 'draft after finalized' -Changelog "$release`n`n## [0.1.0] - Planned`n$notes"
Assert-Rejected 'empty Added' -Changelog "$heading`n`n### Added"
Assert-Rejected 'bullet outside Added' -Changelog "$heading`n- Read MSI properties.`n`n### Added"
Assert-Rejected 'extra section' -Changelog "$release`n`n### Fixed`n- Read MSI properties."

foreach ($phrase in @('TBD', 'TODO', 'planned', 'unreleased', 'unpublished', 'not yet published', 'coming soon',
    'now', 'no longer', 'previously', 'formerly', 'used to', 'fixed', 'fixes', 'corrected', 'resolved',
    'addressed', 'this removes', 'this fixes', 'changed from')) {
    Assert-Rejected "release text $phrase" -Changelog "$heading`n`n### Added`n`n- $phrase."
}
foreach ($marker in @('![Status: Unreleased](badge)', '## Installation (Coming Soon)',
    "> [!IMPORTANT]`n> This package has not yet`n> been released.",
    '> The NuGet package is not available at this time.')) {
    Assert-Rejected "root README $marker" -Root "$marker`n`n$readme"
    Assert-Rejected "packed README $marker" -Packed "$marker`n`n$readme"
}
Assert-Rejected 'root README wrong install version' -Root $readme.Replace('0.1.0', '0.1.1')
Assert-Rejected 'packed README wrong install version' -Packed $readme.Replace('0.1.0', '0.1.1')
Write-Host 'Release-state controls passed.'
