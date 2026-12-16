param(
    [Parameter(Mandatory)][string] $PackageDirectory,
    [Parameter(Mandatory)][string] $Version,
    [string] $LibraryHash,
    [string] $SymbolsHash
)

$ErrorActionPreference = 'Stop'
if ($Version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
    throw 'Expected a stable package version.'
}
$stem = "KeelMatrix.MsiProperties.$Version"
$expected = @("$stem.nupkg", "$stem.snupkg")
$files = @(Get-ChildItem -LiteralPath $PackageDirectory -Force)
if ($files.Count -ne 2 -or @($files | Where-Object { $_.PSIsContainer -or $_.Name -cnotin $expected }).Count) {
    throw "Expected only $($expected -join ', ') in the package directory."
}
$library = ($files | Where-Object Name -CEQ $expected[0]).FullName
$symbols = ($files | Where-Object Name -CEQ $expected[1]).FullName
if ($PSBoundParameters.ContainsKey('LibraryHash') -or $PSBoundParameters.ContainsKey('SymbolsHash')) {
    if ($LibraryHash -notmatch '^[0-9a-f]{64}$' -or $SymbolsHash -notmatch '^[0-9a-f]{64}$' -or
        (Get-FileHash -LiteralPath $library).Hash -ine $LibraryHash -or
        (Get-FileHash -LiteralPath $symbols).Hash -ine $SymbolsHash) {
        throw 'The downloaded archives must match both artifact hashes from validation.'
    }
}
[pscustomobject] @{ Library = $library; Symbols = $symbols }
