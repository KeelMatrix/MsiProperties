param(
    [Parameter(Mandatory)][string] $PackageDirectory,
    [switch] $AllowMissingIcon,
    [string] $Tag
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = Split-Path $PSScriptRoot
$packageOutput = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PackageDirectory)
$project = 'src/KeelMatrix.MsiProperties/KeelMatrix.MsiProperties.csproj'

function Invoke-Check([string] $Name, [scriptblock] $Body) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    Write-Host "Running $Name"
    try { & $Body } finally { Write-Host "$Name finished in $($timer.Elapsed.TotalSeconds.ToString('F2')) seconds" }
}

Push-Location $repo
try {
    if (Test-Path -LiteralPath $packageOutput) {
        if (@(Get-ChildItem -LiteralPath $packageOutput -Force).Count -ne 0) { throw 'The package output must be empty.' }
    } else {
        New-Item -Path $packageOutput -ItemType Directory | Out-Null
    }
    $commit = git rev-parse HEAD
    $provisional = $AllowMissingIcon -and !$Tag -and !(Test-Path -LiteralPath 'icon.png' -PathType Leaf)
    $packArguments = @()
    if ($provisional) {
        Write-Host 'Building an inspection package without the repository icon.'
        $packArguments += '-p:PackageIcon='
    }

    Invoke-Check 'repository ignores' {
        git check-ignore --quiet -- .vs/settings.json
        git check-ignore --quiet -- .idea/workspace.xml
        git check-ignore --quiet -- src/Project.csproj.user
        git check-ignore --quiet -- TestResults/test.trx
    }
    Invoke-Check 'dotnet restore --configfile NuGet.config --locked-mode' {
        dotnet restore --configfile NuGet.config --locked-mode
    }
    Invoke-Check 'dotnet format --verify-no-changes --no-restore' {
        dotnet format --verify-no-changes --no-restore
    }
    Invoke-Check 'dotnet build -c Release --no-restore' {
        dotnet build -c Release --no-restore
    }
    Invoke-Check 'dotnet test -c Release --no-build --no-restore' {
        dotnet test -c Release --no-build --no-restore --blame-hang-timeout 45s
    }
    Invoke-Check 'dotnet pack -c Release --no-build --no-restore' {
        dotnet pack $project -c Release --no-build --no-restore --output $packageOutput @packArguments
    }
    Invoke-Check 'release-state controls' {
        & "$repo/tests/Test-ReleaseState.ps1"
    }
    Invoke-Check 'package inspection' {
        & "$PSScriptRoot/Test-Package.ps1" -PackageDirectory $packageOutput -Commit $commit -WithoutIcon:$provisional -Tag $Tag
    }
} finally { Pop-Location }
