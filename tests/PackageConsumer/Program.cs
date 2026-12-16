using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using KeelMatrix.MsiProperties;

if (args.Length != 2)
    throw new ArgumentException("Supply an MSI file and the expected asset target framework.");

var framework = typeof(MsiPropertyReader).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
if (!string.Equals(args[1], framework, StringComparison.Ordinal))
    throw new InvalidOperationException($"Expected package asset {args[1]}, loaded {framework}.");

using var input = File.OpenRead(args[0]);
var result = MsiPropertyReader.Read(input);
if (result.Status != MsiReadStatus.Success || !result.Properties.TryGetValue("ProductVersion", out var version))
    throw new InvalidOperationException($"Could not read an authored ProductVersion: {result.Status}, {result.DiagnosticCode}.");

using var content = new MemoryStream();
using (var writer = new BinaryWriter(content, new UTF8Encoding(false), leaveOpen: true))
{
    foreach (var property in result.Properties)
    {
        writer.Write(property.Key);
        writer.Write(property.Value);
    }
}

using var sha256 = SHA256.Create();
content.Position = 0;
string hash = string.Concat(sha256.ComputeHash(content).Select(value => value.ToString("x2")));
Console.WriteLine($"{result.CodePage},{result.StringReferenceWidth},{result.Properties.Count},{hash}");
Console.WriteLine(version);
