# Contributing

Use the .NET SDK in [global.json](global.json). Build and test with the controlled package sources:

```sh
dotnet restore --configfile NuGet.config --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --no-restore
```

See [installer fixtures](tests/fixtures/README.md) for the independently authored test materials and how their property maps are compared. Use [private vulnerability reporting](SECURITY.md) for security issues.
