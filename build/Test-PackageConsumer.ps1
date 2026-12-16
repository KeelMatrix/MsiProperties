param(
    [Parameter(Mandatory)][string] $PackageDirectory,
    [Parameter(Mandatory)][string] $WorkDirectory,
    [ValidateSet('10', '11', 'Framework')][string[]] $Runtime = @('10', '11'),
    [string] $FixtureDirectory,
    [switch] $CompareWindowsOracle
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path $PSScriptRoot
$testRoot = Join-Path $repo 'tests'
$packages = (Resolve-Path -LiteralPath $PackageDirectory).Path
$work = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkDirectory)
$packageFile = @(Get-ChildItem -LiteralPath $packages -File -Filter '*.nupkg')
$id = 'KeelMatrix.MsiProperties'
if ($packageFile.Count -ne 1 -or $packageFile[0].Name -cnotmatch '^KeelMatrix\.MsiProperties\.(\d+\.\d+\.\d+)\.nupkg$') {
    throw 'Expected the single KeelMatrix.MsiProperties package in the local feed.'
}
$version = $Matches[1]
if (Test-Path -LiteralPath $work) {
    if (@(Get-ChildItem -LiteralPath $work -Force).Count -ne 0) { throw 'The consumer work directory must be empty.' }
} else {
    New-Item -Path $work -ItemType Directory | Out-Null
}

function Confirm-WindowsMap($Fixture, [string] $File) {
    $oracle = & (Join-Path $testRoot 'fixtures/Read-WindowsPropertyTable.ps1') $File | ConvertFrom-Json -AsHashtable
    $keys = [string[]] @($oracle.Keys)
    [Array]::Sort($keys, [StringComparer]::Ordinal)
    $memory = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($memory)
    try {
        foreach ($key in $keys) {
            $writer.Write($key)
            $writer.Write([string] $oracle[$key])
        }
        $memory.Position = 0
        if ((Get-FileHash -InputStream $memory).Hash -ine $Fixture.propertiesSha256 -or $keys.Length -ne $Fixture.propertyCount) {
            throw "Windows Installer's read-only Property map differs for $($Fixture.name)."
        }
    } finally { $writer.Dispose(); $memory.Dispose() }
}

$cache = Join-Path $work 'packages'
if (!$FixtureDirectory) { $FixtureDirectory = Join-Path $work 'fixtures' }
$FixtureDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($FixtureDirectory)
New-Item -Path $FixtureDirectory -ItemType Directory -Force | Out-Null
$fixtures = Get-Content -Raw (Join-Path $testRoot 'fixtures/installers.json') | ConvertFrom-Json
foreach ($fixture in $fixtures) {
    $file = Join-Path $FixtureDirectory "$($fixture.name).msi"
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        Invoke-WebRequest -Uri $fixture.url -OutFile $file -TimeoutSec 120
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ine $fixture.sha256) {
        throw "Installer hash mismatch for $($fixture.name)."
    }
    if ($CompareWindowsOracle) { Confirm-WindowsMap $fixture $file }
}

$escapedFeed = [Security.SecurityElement]::Escape($packages)
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="artifact" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="artifact"><package pattern="$id" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content (Join-Path $work 'NuGet.config')
Copy-Item -LiteralPath (Join-Path $repo 'global.json') -Destination $work
$previousCache = $env:NUGET_PACKAGES
$env:NUGET_PACKAGES = $cache
Push-Location $work
try {
    $runtimeList = @(dotnet --list-runtimes)
    $lanes = @(
        if ($Runtime -contains '10' -or $Runtime -contains '11') {
            @{ Name = 'modern'; Tfm = 'net10.0'; Asset = 'net8.0'; AssetName = '.NETCoreApp,Version=v8.0' }
            @{ Name = 'standard'; Tfm = 'net10.0'; Asset = 'netstandard2.0'; AssetName = '.NETStandard,Version=v2.0' }
        }
        if ($Runtime -contains 'Framework') {
            if (!$IsWindows) { throw '.NET Framework requires Windows.' }
            @{ Name = 'framework'; Tfm = 'net481'; Asset = 'netstandard2.0'; AssetName = '.NETStandard,Version=v2.0' }
        }
    )
    foreach ($lane in $lanes) {
        $name = $lane.Name
        $dir = New-Item -Path (Join-Path $work $name) -ItemType Directory
        Copy-Item -LiteralPath (Join-Path $testRoot 'PackageConsumer/Program.cs') -Destination $dir
        $reference = '<PackageReference Include="{0}" Version="[{1}]" />' -f $id, $version
        if ($name -eq 'framework') {
            [xml] $versions = Get-Content -Raw (Join-Path $repo 'Directory.Packages.props')
            $referenceVersion = ($versions.Project.ItemGroup.PackageVersion | Where-Object Include -ceq 'Microsoft.NETFramework.ReferenceAssemblies').Version
            $reference += '<PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="[{0}]" PrivateAssets="all" />' -f $referenceVersion
        }
        $project = Join-Path $dir 'Consumer.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>$($lane.Tfm)</TargetFramework>
    <LangVersion>latestMajor</LangVersion>
    <IsPackable>false</IsPackable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>
    <NuGetAuditMode>all</NuGetAuditMode>
  </PropertyGroup>
  <ItemGroup>$reference</ItemGroup>
</Project>
"@ | Set-Content $project

        dotnet restore $project --configfile (Join-Path $work 'NuGet.config') --packages $cache --no-http-cache
        dotnet build $project -c Release --no-restore
        $bin = Join-Path $dir "bin/Release/$($lane.Tfm)"
        $loadedAsset = Join-Path $bin "$id.dll"
        $feedAsset = Join-Path $cache ("{0}/{1}/lib/{2}/{3}.dll" -f $id.ToLowerInvariant(), $version, $lane.Asset, $id)
        # Exercise the exact netstandard DLL on modern runtimes while retaining the consumer dependency graph.
        if ($name -eq 'standard') { Copy-Item -LiteralPath $feedAsset -Destination $loadedAsset -Force }
        if ((Get-FileHash $loadedAsset).Hash -cne (Get-FileHash $feedAsset).Hash) {
            throw "The consumer did not receive the expected $($lane.Asset) package DLL."
        }

        $laneRuntimes = if ($name -eq 'framework') { @('Framework') } else { @($Runtime | Where-Object { $_ -ne 'Framework' }) }
        foreach ($major in $laneRuntimes) {
            $runtimeVersion = $major
            if ($major -ne 'Framework') {
                $runtimeVersion = $runtimeList | ForEach-Object {
                    if ($_ -match "^Microsoft\.NETCore\.App ($major\.\d+\.\d+) ") { [version] $Matches[1] }
                } | Sort-Object -Descending | Select-Object -First 1
                if (!$runtimeVersion) { throw "No serviced .NET $major runtime was found." }
            }
            foreach ($fixture in $fixtures) {
                $file = Join-Path $FixtureDirectory "$($fixture.name).msi"
                $expected = "$($fixture.codePage),$($fixture.referenceWidth),$($fixture.propertyCount),$($fixture.propertiesSha256)"
                $arguments = @($file, $lane.AssetName)
                if ($fixture.cabinetBytes) { $arguments += @($fixture.cabinetOffset, $fixture.cabinetBytes) }
                $result = if ($name -eq 'framework') {
                    & (Join-Path $bin 'Consumer.exe') @arguments
                } else {
                    dotnet exec --fx-version $runtimeVersion (Join-Path $bin 'Consumer.dll') @arguments
                }
                if ($result.Count -ne 2 -or $result[0] -cne $expected -or $result[1] -cne $fixture.productVersion) {
                    throw "Property comparison failed for $($fixture.name), $($lane.Asset), runtime $runtimeVersion."
                }
                Write-Host "$runtimeVersion $($lane.Asset) $($fixture.name) $($fixture.propertyCount) properties matched"
            }
        }
    }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previousCache
}
