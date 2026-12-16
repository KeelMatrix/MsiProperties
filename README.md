# KeelMatrix.MsiProperties

![Status: Unreleased](https://img.shields.io/badge/Status-Unreleased-yellow)

Read authored MSI Property-table values in managed code on Windows, Linux and macOS without running Windows Installer.

> [!IMPORTANT]
> This project is currently under active development and has not yet
> been released. The NuGet package is not available at this time.
> Installation instructions are provided in anticipation of the first
> public release.

## Installation (Coming Soon)

```sh
dotnet add package KeelMatrix.MsiProperties --version 0.1.0
```

## Read an authored ProductVersion

Open an existing MSI, such as the LAPS 6.2.0.0 installer. This example reads the authored value and formats a numeric version for display.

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

The property map retains the original text. A successful read can contain zero properties or omit `ProductVersion`. Validate or escape authored text for its destination before displaying, logging or passing it to other tools. See the [security](SECURITY.md) and [privacy](PRIVACY.md) guidance.

## Read results and limits

Use an MSI with the standard Property table. The library accepts compound files (CFB v3 and v4) that identify as MSI packages. It supports ASCII for code page 0, Windows-1251, Windows-1252 and strict UTF-8. Keys and values preserve authored case, whitespace, empty values and control characters. Keys are case-sensitive and enumerate in ordinal order.

Supply a readable, seekable stream with a stable length. Keep it exclusively available during the read. The library starts at offset zero, leaves the bytes unchanged and keeps the stream open. The final position is unspecified. Cancellation and caller I/O errors propagate to the caller. Cancellation is cooperative and cannot interrupt a synchronous operation on the caller's stream.

| Status | Meaning |
| --- | --- |
| `Success` | All authored properties were read. A declared table can be empty. |
| `MissingPropertyTable` | The package has no Property table. |
| `Unsupported` | Check the diagnostic for an unsupported format, code page or schema. |
| `Malformed` | The container or metadata is damaged or inconsistent. Reject the input or obtain a fresh copy. |
| `LimitExceeded` | The selected budget was exhausted. The diagnostic identifies the affected limit. |

Only a successful result contains properties. `CodePage` and `StringReferenceWidth` are available once the pool header has been read. The reference width is reported in bytes. For `LimitExceeded`, a caller that set a lower limit can choose a larger limit up to the built-in ceiling.

| `MsiReadOptions` property | Default and ceiling |
| --- | ---: |
| `MaxContainerBytes` | 2,147,483,648 |
| `MaxMetadataStreamBytes` | 16,777,216 per stream |
| `MaxStringBytes` | 1,048,576 per encoded string |
| `MaxStringPoolEntries` | 1,000,000 excluding index zero |
| `MaxProperties` | 65,536 rows |
| `MaxReadBytes` | 268,435,456 requested bytes, including rereads |
| `MaxStreamOperations` | 1,000,000 reads, seeks, length and position operations |

## Compatibility and scope

The package contains `net8.0` and `netstandard2.0` assets. The deployment targets are .NET 10 and .NET 11 on Windows x64, Linux x64 and macOS arm64, plus .NET Framework 4.8.1 on supported Windows 11 x64. The `net8.0` asset defines a compile-time API floor. NativeAOT, mobile, Unity and browser support are outside the package scope.

The reader returns authored text. Installer actions, transforms, patches, signature verification and payload extraction are outside its scope. Use Windows Installer or WiX DTF on Windows for installer database workflows, or [msitools](https://wiki.gnome.org/msitools) for command-line database inspection on Unix.

See [contributor verification](CONTRIBUTING.md) for the installer comparisons.

## License

[MIT](LICENSE). See the [third-party notices](THIRD-PARTY-NOTICES.md) for dependency licenses and source links.
