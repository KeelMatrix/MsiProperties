param(
    [Parameter(Mandatory)][string] $PackageDirectory,
    [Parameter(Mandatory)][string] $Commit,
    [switch] $WithoutIcon,
    [string] $Tag
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$projectDir = Join-Path $repo 'src/KeelMatrix.MsiProperties'
$project = Join-Path $projectDir 'KeelMatrix.MsiProperties.csproj'
$id = 'KeelMatrix.MsiProperties'
$evaluated = dotnet msbuild $project -nologo -getProperty:Version,PackageId,PackageTags,RepositoryUrl,PackageProjectUrl,TargetFrameworks,PackageReadmeFile,PackageIcon
if ($LASTEXITCODE -ne 0) { throw 'Could not evaluate the package project.' }
$properties = ($evaluated | ConvertFrom-Json).Properties
$version = $properties.Version
if ($properties.PackageId -cne $id -or $version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
    throw 'Expected a single stable KeelMatrix.MsiProperties package.'
}
$identity = "$id.$version"
$pair = & "$PSScriptRoot/Get-PackagePair.ps1" -PackageDirectory $PackageDirectory -Version $version
$manifest = Get-Content -Raw (Join-Path $repo 'keelmatrix.website.json') | ConvertFrom-Json -AsHashtable
$tags = @($properties.PackageTags -split ';')
$sentinels = @($tags | Where-Object { $_ -match '^keelmatrix-' })
if ($manifest.schemaVersion -ne 1 -or $manifest.packages.Count -ne 1 -or $manifest.packages.Keys -cnotcontains $id -or
    $manifest.packages[$id].visibility -cne 'public-product' -or $manifest.packages[$id].role -cne 'primary' -or
    $sentinels.Count -ne 2 -or $sentinels -cnotcontains 'keelmatrix-public-product' -or $sentinels -cnotcontains 'keelmatrix-primary' -or
    $properties.RepositoryUrl -cne 'https://github.com/KeelMatrix/MsiProperties' -or
    $properties.PackageProjectUrl -cne $properties.RepositoryUrl -or $properties.TargetFrameworks -cne 'net8.0;netstandard2.0' -or
    $properties.PackageReadmeFile -cne 'README.md' -or $properties.PackageIcon -cne 'icon.png') {
    throw 'Website classification and evaluated package metadata must agree.'
}

function Read-EntryText($archive, [string] $name) {
    $reader = [IO.StreamReader]::new($archive.GetEntry($name).Open())
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Get-EntryHash($archive, [string] $name) {
    $stream = $archive.GetEntry($name).Open()
    try { (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
}

function Assert-Entries($archive, [string[]] $expected) {
    $metadata = @($archive.Entries.FullName | Where-Object { $_ -cmatch '^package/services/metadata/core-properties/nuget\.psmdcp$' })
    $actual = @($archive.Entries.FullName)
    $expected += @('[Content_Types].xml', '_rels/.rels', "$id.nuspec") + $metadata
    if ($metadata.Count -ne 1 -or $actual.Count -ne $expected.Count -or
        @($actual | Select-Object -Unique).Count -ne $actual.Count -or
        @(Compare-Object $actual $expected -CaseSensitive).Count) {
        throw "Unexpected entries in archive: $($actual -join ', ')"
    }
    $actual | Sort-Object | ForEach-Object { Write-Host "  $_" }
}

$iconPath = Join-Path $repo 'icon.png'
if ($Tag -and $WithoutIcon) { throw 'A release package requires the repository icon.' }
if ($WithoutIcon -and (Test-Path -LiteralPath $iconPath)) { throw 'Use configured packing when the icon is available.' }
if (!$WithoutIcon) {
    if (!(Test-Path -LiteralPath $iconPath -PathType Leaf)) { throw 'The configured repository icon is missing.' }
    $png = [IO.File]::ReadAllBytes($iconPath)
    if ($png.Length -lt 33 -or $png.Length -gt 200000 -or
        [Convert]::ToHexString($png, 0, 16) -cne '89504E470D0A1A0A0000000D49484452' -or
        [Convert]::ToHexString($png, 16, 8) -cne '0000020000000200') {
        throw 'Expected a 512 by 512 PNG of at most 200 KB.'
    }
}

$nupkg = [IO.Compression.ZipFile]::OpenRead($pair.Library)
try {
    $symbols = [IO.Compression.ZipFile]::OpenRead($pair.Symbols)
    $docs = @('README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md')
    $expectedPackage = $docs + @("lib/net8.0/$id.dll", "lib/net8.0/$id.xml", "lib/netstandard2.0/$id.dll", "lib/netstandard2.0/$id.xml")
    if (!$WithoutIcon) { $expectedPackage += 'icon.png' }
    Write-Host "$identity.nupkg"
    Assert-Entries $nupkg $expectedPackage
    Write-Host "$identity.snupkg"
    Assert-Entries $symbols @("lib/net8.0/$id.pdb", "lib/netstandard2.0/$id.pdb")

    foreach ($doc in $docs) {
        $source = if ($doc -ceq 'README.md') { Join-Path $projectDir $doc } else { Join-Path $repo $doc }
        if ((Get-EntryHash $nupkg $doc) -cne (Get-FileHash -LiteralPath $source).Hash) {
            throw "Packed $doc differs from its committed input."
        }
    }
    if (!$WithoutIcon -and (Get-EntryHash $nupkg 'icon.png') -cne (Get-FileHash $iconPath).Hash) {
        throw 'The packed image differs from the repository icon.'
    }

    [xml] $spec = Read-EntryText $nupkg "$id.nuspec"
    $meta = $spec.package.metadata
    if ($meta.id -cne $id -or $meta.version -cne $version -or $meta.authors -cne 'KeelMatrix' -or
        $meta.copyright -cne 'Copyright (c) 2026 KeelMatrix' -or
        $meta.license.InnerText -cne 'MIT' -or $meta.license.type -cne 'expression' -or
        $meta.readme -cne 'README.md' -or $meta.repository.commit -cne $Commit -or
        $meta.repository.type -cne 'git' -or $meta.repository.url -cne $properties.RepositoryUrl -or
        $meta.projectUrl -cne $properties.PackageProjectUrl -or
        @(Compare-Object $tags ($meta.tags -split '[;\s]+' | Where-Object { $_ }) -CaseSensitive).Count -or
        ($WithoutIcon -and $null -ne $meta.icon) -or (!$WithoutIcon -and $meta.icon -cne 'icon.png')) {
        throw 'Packed identity, repository, README, license, tags or icon metadata is inconsistent.'
    }
    [xml] $symbolSpec = Read-EntryText $symbols "$id.nuspec"
    $symbolMeta = $symbolSpec.package.metadata
    $symbolTypes = @($symbolMeta.packageTypes.packageType)
    if ($null -ne $meta.packageTypes -or $symbolTypes.Count -ne 1 -or $symbolTypes[0].name -cne 'SymbolsPackage' -or
        $symbolMeta.id -cne $meta.id -or $symbolMeta.version -cne $meta.version -or
        $symbolMeta.projectUrl -cne $meta.projectUrl -or $symbolMeta.repository.OuterXml -cne $meta.repository.OuterXml -or
        $symbolMeta.dependencies.OuterXml -cne $meta.dependencies.OuterXml) {
        throw 'Symbol package type, identity, dependency groups or repository provenance differs from the library.'
    }
    $groups = @($meta.dependencies.group)
    [xml] $central = Get-Content -Raw (Join-Path $repo 'Directory.Packages.props')
    $versions = @{}
    foreach ($reference in $central.Project.ItemGroup.PackageVersion) {
        if ($reference.Include -cin @('OpenMcdf', 'System.Text.Encoding.CodePages')) {
            $versions.Add($reference.Include, $reference.Version)
        }
    }
    if ($groups.Count -ne 2 -or @(Compare-Object @('net8.0', '.NETStandard2.0') $groups.targetFramework -CaseSensitive).Count) {
        throw 'Unexpected package dependency groups.'
    }
    foreach ($group in $groups) {
        $deps = @($group.dependency)
        if ($deps.Count -ne 2 -or @(Compare-Object @($versions.Keys) $deps.id -CaseSensitive).Count) { throw 'Unexpected runtime dependencies.' }
        foreach ($dependency in $deps) {
            if ($dependency.version -cne $versions[$dependency.id]) { throw "Unexpected $($dependency.id) version." }
        }
    }

    Add-Type -AssemblyName System.Reflection.Metadata
    foreach ($tfm in @('net8.0', 'netstandard2.0')) {
        $copy = [IO.MemoryStream]::new()
        $entry = $symbols.GetEntry("lib/$tfm/$id.pdb").Open()
        try {
            $entry.CopyTo($copy)
            $copy.Position = 0
            $provider = [System.Reflection.Metadata.MetadataReaderProvider]::FromPortablePdbStream($copy)
            try {
                $reader = $provider.GetMetadataReader()
                $dllEntry = $nupkg.GetEntry("lib/$tfm/$id.dll").Open()
                $dll = [IO.MemoryStream]::new()
                try {
                    $dllEntry.CopyTo($dll)
                    $dll.Position = 0
                    $pe = [System.Reflection.PortableExecutable.PEReader]::new($dll)
                    try {
                        $debug = $pe.ReadDebugDirectory()
                        $codeView = @($debug | Where-Object Type -EQ 'CodeView')
                        $checksums = @($debug | Where-Object Type -EQ 'PdbChecksum')
                        if ($codeView.Count -ne 1 -or !$codeView[0].IsPortableCodeView -or $checksums.Count -ne 1) {
                            throw "Expected a portable PDB reference and checksum for $tfm."
                        }
                        $reference = $pe.ReadCodeViewDebugDirectoryData($codeView[0])
                        $pdb = $reader.DebugMetadataHeader
                        $pdbId = [System.Reflection.Metadata.BlobContentId]::new($pdb.Id)
                        if ($reference.Guid -ne $pdbId.Guid -or $codeView[0].Stamp -ne $pdbId.Stamp -or $reference.Age -ne 1) {
                            throw "The portable PDB does not match the $tfm DLL."
                        }
                        $checksum = $pe.ReadPdbChecksumDebugDirectoryData($checksums[0])
                        # The deterministic checksum covers the whole PDB with its content ID zeroed.
                        $pdbBytes = $copy.ToArray()
                        [Array]::Clear($pdbBytes, $pdb.IdStartOffset, $pdb.Id.Length)
                        if ($checksum.AlgorithmName -cne 'SHA256' -or
                            [Convert]::ToHexString([byte[]] $checksum.Checksum) -cne
                            [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($pdbBytes))) {
                            throw "The portable PDB checksum does not match the $tfm DLL."
                        }
                    } finally { $pe.Dispose() }
                } finally { $dllEntry.Dispose(); $dll.Dispose() }
                $sourceLinks = @(
                    foreach ($handle in $reader.CustomDebugInformation) {
                        $info = $reader.GetCustomDebugInformation($handle)
                        if ($reader.GetGuid($info.Kind) -eq [guid]'CC110556-A091-4D38-9FEC-25AB9A351A6A') {
                            [Text.Encoding]::UTF8.GetString($reader.GetBlobBytes($info.Value)) | ConvertFrom-Json -AsHashtable
                        }
                    }
                )
                if ($sourceLinks.Count -ne 1 -or $sourceLinks[0].documents.Count -ne 1 -or
                    @($sourceLinks[0].documents.Keys)[0] -cne '/_/*' -or
                    @($sourceLinks[0].documents.Values)[0] -cne "https://raw.githubusercontent.com/KeelMatrix/MsiProperties/$Commit/*") {
                    throw "Unexpected portable PDB SourceLink mapping for $tfm."
                }
            } finally { $provider.Dispose() }
        } finally { $entry.Dispose(); $copy.Dispose() }
    }
    if ($Tag) {
        & "$PSScriptRoot/Test-ReleaseState.ps1" -Version $version -Tag $Tag `
            -Changelog (Get-Content -Raw (Join-Path $repo 'CHANGELOG.md')) `
            -RootReadme (Get-Content -Raw (Join-Path $repo 'README.md')) `
            -PackedReadme (Read-EntryText $nupkg 'README.md')
    }
    Write-Host $spec.OuterXml
} finally {
    if ($null -ne $symbols) { $symbols.Dispose() }
    $nupkg.Dispose()
}
Get-ChildItem -LiteralPath $PackageDirectory -File | Get-FileHash | Format-Table Hash, Path -AutoSize
