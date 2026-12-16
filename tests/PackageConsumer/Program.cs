using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using KeelMatrix.MsiProperties;

if (args.Length != 2 && args.Length != 4)
    throw new ArgumentException("Supply an MSI file, the expected asset target framework and an optional cabinet offset and length.");

var framework = typeof(MsiPropertyReader).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
if (!string.Equals(args[1], framework, StringComparison.Ordinal))
    throw new InvalidOperationException($"Expected package asset {args[1]}, loaded {framework}.");

string[] encodingsBefore = HostCodePages();
using var input = File.OpenRead(args[0]);
using Stream inspected = args.Length == 4 ? new CabinetGuard(input, long.Parse(args[2]), long.Parse(args[3])) : input;
var result = MsiPropertyReader.Read(inspected);
var limited = MsiPropertyReader.Read(inspected, new MsiReadOptions(maxReadBytes: 7));
if (limited.Status != MsiReadStatus.LimitExceeded || limited.DiagnosticCode != MsiDiagnosticCode.ReadByteLimit ||
    limited.Properties.Count != 0 || !inspected.CanRead)
{
    throw new InvalidOperationException("The package failed the lower read budget or changed stream ownership.");
}
if (!HostCodePages().SequenceEqual(encodingsBefore, StringComparer.Ordinal))
    throw new InvalidOperationException("The package changed process-wide code page resolution.");
if (result.Status != MsiReadStatus.Success)
    throw new InvalidOperationException($"Could not read the Property table ({result.Status}, {result.DiagnosticCode}).");
if (!result.Properties.TryGetValue("ProductVersion", out var version))
    throw new InvalidOperationException("The fixture has no authored ProductVersion.");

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
Console.WriteLine($"{RuntimeInformation.OSDescription} | OS {RuntimeInformation.OSArchitecture} | process {RuntimeInformation.ProcessArchitecture} | {RuntimeInformation.FrameworkDescription}");
var provider = typeof(CodePagesEncodingProvider).Assembly;
Console.WriteLine($"CodePages assembly {provider.FullName} | {provider.Location}");
Console.WriteLine($"Host code pages unchanged ({string.Join(", ", encodingsBefore)}).");

static string[] HostCodePages() => new[] { 0, 932, 1251, 1252 }.Select(page =>
{
    try
    {
        Encoding encoding = Encoding.GetEncoding(page);
        return $"{page}={encoding.CodePage}/{encoding.GetType().FullName}";
    }
    catch (NotSupportedException)
    {
        return $"{page}=unsupported";
    }
}).ToArray();

sealed class CabinetGuard(Stream input, long start, long length) : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => input.Length;
    public override long Position { get => input.Position; set => input.Position = value; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (input.Position < start + length && input.Position + count > start && count != 0)
            throw new InvalidOperationException("The reader accessed an embedded cabinet sector.");

        return input.Read(buffer, offset, count);
    }

    public override long Seek(long offset, SeekOrigin origin) => input.Seek(offset, origin);
    public override void Flush() => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
