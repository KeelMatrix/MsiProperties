param(
    [Parameter(Mandatory)][string] $Version,
    [Parameter(Mandatory)][string] $Tag,
    [Parameter(Mandatory)][AllowEmptyString()][string] $Changelog,
    [Parameter(Mandatory)][AllowEmptyString()][string] $RootReadme,
    [Parameter(Mandatory)][AllowEmptyString()][string] $PackedReadme
)

$ErrorActionPreference = 'Stop'
if ($Tag -cne "v$Version") { throw "Expected release tag v$Version." }

# Count all target headings before checking the date so draft duplicates also fail.
$target = [regex]::Escape($Version)
$headings = [regex]::Matches($Changelog, '(?m)^ {0,3}##[ \t]+([^\r\n]+)')
$release = @($headings | Where-Object { $_.Groups[1].Value -match "^\[?$target(?=\]|\s|$)" })
if ($release.Count -ne 1) { throw 'Expected one changelog entry for the release version.' }

$heading = [regex]::Match($release[0].Groups[1].Value, "^\[$target\] - (\d{4}-\d{2}-\d{2})[ \t]*$")
if (!$heading.Success) { throw 'Expected a dated changelog heading for the release version.' }
$date = [datetime]::ParseExact($heading.Groups[1].Value, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
if ($date.Date -gt [datetime]::UtcNow.Date) { throw 'The release date is in the future.' }

$start = $release[0].Index + $release[0].Length
$next = $headings | Where-Object Index -GT $start | Select-Object -First 1
$end = if ($null -eq $next) { $Changelog.Length } else { $next.Index }
$entry = $Changelog.Substring($start, $end - $start)
$sections = [regex]::Matches($entry, '(?m)^ {0,3}#{3,}[ \t]+([^\r\n]+)')
if ($sections.Count -ne 1 -or $sections[0].Groups[1].Value.Trim() -cne 'Added' -or
    $entry.Substring(0, $sections[0].Index).Trim() -ne '' -or
    $entry.Substring($sections[0].Index + $sections[0].Length) -cnotmatch '(?m)^- [^\s#]') {
    throw 'A first release needs an Added section with release notes.'
}
$notes = $entry -replace '\s+', ' '
if ($notes -match '\b(?:TBD|TODO|unreleased|unpublished|planned|coming soon|not\s+(?:(?:yet|been)\s+)*(?:released|published))\b' -or
    $notes -match '\b(?:now|no longer|previously|formerly|used to|fixed|fixes|corrected|resolved|addressed|this removes|this fixes|changed from)\b') {
    throw 'Release notes contain a placeholder or unreleased remediation wording.'
}

$command = '(?m)^dotnet add package KeelMatrix\.MsiProperties --version ' + $target + '\r?$'
foreach ($readme in @($RootReadme, $PackedReadme)) {
    if ($readme -match 'status-unreleased|Status:\s*Unreleased|Installation\s*\(Coming Soon\)|has not yet\s+(?:>\s*)?been\s+released|NuGet package is not available at this time|provided in anticipation of the first' -or
        $readme -cnotmatch '(?m)^## Install\r?$' -or $readme -cnotmatch $command) {
        throw 'Finalize the installation heading, release markers and versioned install command in both READMEs.'
    }
}
