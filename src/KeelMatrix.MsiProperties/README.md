# KeelMatrix.MsiProperties

Read authored MSI Property-table values in managed code on Windows, Linux and macOS without running Windows Installer.

## Install

```sh
dotnet add package KeelMatrix.MsiProperties --version 0.1.0
```

## Read an authored ProductVersion

```csharp
using System;
using System.IO;
using KeelMatrix.MsiProperties;

using var input = File.OpenRead("setup.msi");
var result = MsiPropertyReader.Read(input);

if (result.Properties.TryGetValue("ProductVersion", out var version))
    Console.WriteLine(version);
else
    Console.WriteLine($"{result.Status}: {result.DiagnosticCode}");
```

Use an MSI with the standard Property table. The library accepts compound files (CFB v3 and v4) that identify as MSI packages. It supports ASCII for code page 0, Windows-1251, Windows-1252 and strict UTF-8. Keys and values preserve authored case, whitespace, empty values and control characters. Keys are case-sensitive and enumerate in ordinal order.

Supply a readable, seekable stream with a stable length. Keep it exclusively available during the read. The library starts at offset zero, leaves the bytes unchanged and keeps the stream open. The final position is unspecified. Cancellation and caller I/O errors propagate to the caller.

`Success` can include an empty table. `MissingPropertyTable` means the table is absent. Every failure returns an empty map and a diagnostic code. Use `MsiReadOptions` to lower per-call limits. The package reads original values and performs no installer actions, transforms, payload extraction, signature verification or telemetry.

The package has `net8.0` and `netstandard2.0` assets. See the [repository documentation](https://github.com/KeelMatrix/MsiProperties#compatibility-and-scope) for deployment targets, supported inputs and resource ceilings. See the [security policy](https://github.com/KeelMatrix/MsiProperties/blob/main/SECURITY.md) and [third-party notices](https://github.com/KeelMatrix/MsiProperties/blob/main/THIRD-PARTY-NOTICES.md) for security and licensing information.

MIT license.
