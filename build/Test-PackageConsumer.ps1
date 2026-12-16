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
    $sdkList = @(dotnet --list-sdks)
    Write-Host "Archive SHA-256 $((Get-FileHash -LiteralPath $packageFile[0].FullName).Hash)"
    if ($Runtime -contains 'Framework') {
        if (!$IsWindows) { throw '.NET Framework requires Windows.' }
        $os = Get-CimInstance Win32_OperatingSystem
        $release = (Get-ItemProperty 'HKLM:/SOFTWARE/Microsoft/NET Framework Setup/NDP/v4/Full').Release
        Write-Host "$($os.Caption) build $($os.BuildNumber), .NET Framework release key $release"
    }

    foreach ($major in $Runtime) {
        $framework = $major -eq 'Framework'
        $tfm = if ($framework) { 'net481' } else { "net$major.0" }
        $dir = New-Item -Path (Join-Path $work $tfm) -ItemType Directory
        Copy-Item -LiteralPath (Join-Path $testRoot 'PackageConsumer/Program.cs') -Destination $dir
        $runtimeVersion = $major
        if (!$framework) {
            $runtimeVersion = $runtimeList | ForEach-Object {
                if ($_ -match "^Microsoft\.NETCore\.App ($major\.\d+\.\d+) ") { [version] $Matches[1] }
            } | Sort-Object -Descending | Select-Object -First 1
            if (!$runtimeVersion) { throw "No serviced .NET $major runtime was found." }
        }
        if ($major -eq '11') {
            $sdk = $sdkList | ForEach-Object {
                if ($_ -match '^(11\.\d+\.\d+) ') { [version] $Matches[1] }
            } | Sort-Object -Descending | Select-Object -First 1
            if (!$sdk) { throw 'Install a stable .NET 11 SDK for normal net11.0 restore.' }
            @{ sdk = @{ version = "$sdk"; rollForward = 'disable'; allowPrerelease = $false } } |
                ConvertTo-Json | Set-Content (Join-Path $dir 'global.json')
        }

        $reference = '<PackageReference Include="{0}" Version="[{1}]" />' -f $id, $version
        $platform = if ($framework) { '<PlatformTarget>x64</PlatformTarget>' } else { '' }
        $project = Join-Path $dir 'Consumer.csproj'
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>$tfm</TargetFramework>
    $platform
    <LangVersion>latestMajor</LangVersion>
    <IsPackable>false</IsPackable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>
    <NuGetAuditMode>all</NuGetAuditMode>
  </PropertyGroup>
  <ItemGroup>$reference</ItemGroup>
</Project>
"@ | Set-Content $project

        Push-Location $dir
        try {
            Write-Host "$tfm consumer SDK $(dotnet --version)"
            dotnet restore $project --configfile (Join-Path $work 'NuGet.config') --packages $cache --no-http-cache
            dotnet build $project -c Release --no-restore -warnaserror
        } finally { Pop-Location }

        $graph = Get-Content -Raw (Join-Path $dir 'obj/project.assets.json') | ConvertFrom-Json -AsHashtable
        $resolved = @($graph.targets.Values)[0]
        Write-Host "$tfm resolved packages $(@($resolved.Keys | Sort-Object) -join ', ')"
        foreach ($dependency in $resolved.Keys | Where-Object { $_ -match '^(KeelMatrix\.MsiProperties|OpenMcdf|System\.Text\.Encoding\.CodePages|System\.ValueTuple)/' }) {
            Write-Host "$dependency compile [$($resolved[$dependency].compile.Keys -join ', ')], runtime [$($resolved[$dependency].runtime.Keys -join ', ')]"
        }

        $primaryAsset = if ($framework) { 'netstandard2.0' } else { 'net8.0' }
        $assets = @($primaryAsset)
        if (!$framework) { $assets += 'netstandard2.0' }
        $bin = Join-Path $dir "bin/Release/$tfm"
        $loadedAsset = Join-Path $bin "$id.dll"
        foreach ($asset in $assets) {
            $feedAsset = Join-Path $cache ("{0}/{1}/lib/{2}/{3}.dll" -f $id.ToLowerInvariant(), $version, $asset, $id)
            # Also exercise the exact .NET Standard DLL on modern runtimes with the normal dependency graph.
            if ($asset -cne $primaryAsset) { Copy-Item -LiteralPath $feedAsset -Destination $loadedAsset -Force }
            $hash = (Get-FileHash -LiteralPath $loadedAsset).Hash
            if ($hash -cne (Get-FileHash -LiteralPath $feedAsset).Hash) {
                throw "The consumer did not receive the expected $asset package DLL."
            }

            $assetName = if ($asset -eq 'net8.0') { '.NETCoreApp,Version=v8.0' } else { '.NETStandard,Version=v2.0' }
            Write-Host "$tfm $asset application DLL SHA-256 $hash"
            foreach ($fixture in $fixtures) {
                $file = Join-Path $FixtureDirectory "$($fixture.name).msi"
                $expected = "$($fixture.codePage),$($fixture.referenceWidth),$($fixture.propertyCount),$($fixture.propertiesSha256)"
                $arguments = @($file, $assetName)
                if ($fixture.cabinetBytes) { $arguments += @($fixture.cabinetOffset, $fixture.cabinetBytes) }
                $result = if ($framework) {
                    & (Join-Path $bin 'Consumer.exe') @arguments
                } else {
                    dotnet exec --fx-version $runtimeVersion (Join-Path $bin 'Consumer.dll') @arguments
                }
                if ($result.Count -ne 5 -or $result[0] -cne $expected -or $result[1] -cne $fixture.productVersion) {
                    throw "Property comparison failed for $($fixture.name), $asset, runtime $runtimeVersion."
                }
                if ($fixture.name -eq $fixtures[0].name) {
                    $result[2..4] | Write-Host
                }
                Write-Host "$runtimeVersion $asset $($fixture.name) $($fixture.propertyCount) properties matched"
            }
        }
    }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previousCache
}
