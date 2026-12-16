# Contributing

## Build, test and format

Use the .NET SDK in [global.json](global.json). Build and test with the controlled package sources:

```sh
dotnet restore --configfile NuGet.config --locked-mode
dotnet format --verify-no-changes --no-restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --no-restore
```

Unit tests create synthetic MSI metadata controls in memory. See [installer fixtures](tests/fixtures/README.md) for publisher downloads and independent property-map comparisons.

For an intentional public API change, update the XML documentation and `src/KeelMatrix.MsiProperties/PublicAPI.Unshipped.txt`, then build both target frameworks.

## Verify the archives

Run the full package check with PowerShell 7 using fresh output directories. The modern consumer uses the pinned .NET 10 SDK and a stable .NET 11 SDK, with serviced runtimes for both versions.

```powershell
./build/Invoke-Validation.ps1 -PackageDirectory artifacts/packages
./build/Test-PackageConsumer.ps1 -PackageDirectory artifacts/packages -WorkDirectory artifacts/consumer -Runtime 10,11
```

Until the repository icon is present, add `-AllowMissingIcon` to the first command for an inspection build. Release validation requires the configured icon. On Windows add `-CompareWindowsOracle` to compare directly with Windows Installer. On Windows 11 x64, add `Framework` to the runtime list for the .NET Framework 4.8.1 smoke test. The GitHub Windows Server runner provides an additional .NET Framework check. The Framework consumer builds with its normal NuGet assets and binding targets.


## Report an issue

Use GitHub issues for ordinary bugs. Send vulnerability reports through the [private email route](SECURITY.md#reporting-a-vulnerability).
