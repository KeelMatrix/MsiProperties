# KeelMatrix.MsiProperties

Read authored MSI Property-table values in managed code on Windows, Linux and macOS without running Windows Installer.

## Install

```sh
dotnet add package KeelMatrix.MsiProperties --version 0.1.0
```

## Read an authored ProductVersion

Open a local MSI named `setup.msi` with this example.

```csharp
using System;
using System.IO;
using KeelMatrix.MsiProperties;

try
{
    using var input = File.OpenRead("setup.msi");
    var result = MsiPropertyReader.Read(input);

    if (result.Status != MsiReadStatus.Success)
        Console.WriteLine($"MSI read outcome {result.Status} ({result.DiagnosticCode}).");
    else if (!result.Properties.TryGetValue("ProductVersion", out var authored))
        Console.WriteLine("The Property table has no ProductVersion.");
    else if (Version.TryParse(authored, out var version))
        Console.WriteLine(version);
    else
        Console.WriteLine("ProductVersion is present but is not a numeric version.");
}
catch (IOException)
{
    Console.Error.WriteLine("Could not open or read the MSI. Check the file and try again.");
}
catch (UnauthorizedAccessException)
{
    Console.Error.WriteLine("Check your read permissions for the MSI.");
}
```

Use an MSI with the standard Property table. The library accepts compound files (CFB v3 and v4) that identify as MSI packages. It supports ASCII for code page 0, Windows-1251, Windows-1252 and strict UTF-8. Keys and values preserve authored case, whitespace, empty values and control characters. Keys are case-sensitive and enumerate in ordinal order.

Supply a readable, seekable stream with a stable length. Keep it exclusively available during the read. The library starts at offset zero, leaves the bytes unchanged and keeps the stream open. The final position is unspecified. Cancellation is cooperative and cannot interrupt a synchronous operation on the caller's stream.

`Success` can include an empty table. `MissingPropertyTable` means the table is absent. Unsuccessful results contain an empty map and a diagnostic code. Cancellation and caller I/O failures throw exceptions. Use `MsiReadOptions` to lower per-call limits. The package reads original values and performs no installer actions, transforms, payload extraction, signature verification or telemetry.

The sample validates and formats a numeric version for display. If you use the raw authored text, validate or escape it for the destination. See the [security policy](https://github.com/KeelMatrix/MsiProperties/blob/main/SECURITY.md) and [privacy policy](https://github.com/KeelMatrix/MsiProperties/blob/main/PRIVACY.md).

The package has `net8.0` and `netstandard2.0` assets. See [compatibility and scope](https://github.com/KeelMatrix/MsiProperties#compatibility-and-scope), [read results and resource ceilings](https://github.com/KeelMatrix/MsiProperties#read-results-and-limits) and the [third-party notices](https://github.com/KeelMatrix/MsiProperties/blob/main/THIRD-PARTY-NOTICES.md).

MIT license.
