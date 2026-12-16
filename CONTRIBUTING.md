# Contributing

Use the .NET SDK in [global.json](global.json). Build and test with the controlled package sources:

```sh
dotnet restore --configfile NuGet.config --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --no-restore
```

See [installer fixtures](tests/fixtures/README.md) for the independently authored test materials and how their property maps are compared. Use [private vulnerability reporting](SECURITY.md) for security issues.

Run the full package check with PowerShell 7, using new output directories:

```powershell
./build/Invoke-Validation.ps1 -PackageDirectory artifacts/packages
./build/Test-PackageConsumer.ps1 -PackageDirectory artifacts/packages -WorkDirectory artifacts/consumer -Runtime 10,11
```

Until the repository icon is present, add `-AllowMissingIcon` to the first command for an inspection build. Release validation requires the configured icon. On Windows add `-CompareWindowsOracle` to compare directly with Windows Installer. On Windows 11 x64, add `Framework` to the runtime list for the .NET Framework 4.8.1 smoke test. The GitHub Windows Server runner provides an additional .NET Framework check.
