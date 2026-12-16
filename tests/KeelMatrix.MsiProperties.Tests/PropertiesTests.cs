using System.Buffers.Binary;
using System.Text;
using static KeelMatrix.MsiProperties.MsiDiagnosticCode;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class PropertiesTests
{
    [Fact]
    public void PreservesOrdinalOrderWhitespaceControlsAndAnExplicitEmptyValue()
    {
        var fixture = new MsiFixture(65001, 3, 65_536,
            ["b"u8.ToArray(), "B"u8.ToArray(), "  é\u0000\t\r\n [Raw] "u8.ToArray(), []],
            [4, 5], [6, 7])
        { Version = OpenMcdf.Version.V4 };
        using var stream = new MemoryStream(fixture.Write(), writable: false);
        stream.Position = 101;

        var result = MsiPropertyReader.Read(stream);

        Assert.Equal(MsiReadStatus.Success, result.Status);
        Assert.Equal(None, result.DiagnosticCode);
        Assert.Equal(65001, result.CodePage);
        Assert.Equal(3, result.StringReferenceWidth);
        Assert.Equal(["B", "b"], result.Properties.Keys);
        Assert.Equal("", result.Properties["B"]);
        Assert.Equal("  é\u0000\t\r\n [Raw] ", result.Properties["b"]);
        Assert.False(result.Properties.ContainsKey("b "));
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, string>)result.Properties).Clear());
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(0, 65, "A")]
    [InlineData(1251, 0xC0, "А")]
    [InlineData(1252, 0x80, "€")]
    public void DecodesSupportedSingleByteCodePages(int page, byte source, string expected)
    {
        using var stream = new MemoryStream(new MsiFixture(page, strings: ["Key"u8.ToArray(), [source]]).Write());
        var result = MsiPropertyReader.Read(stream);
        Assert.Equal(expected, result.Properties["Key"]);
        Assert.Equal(page, result.CodePage);
        Assert.Equal(2, result.StringReferenceWidth);
    }

    [Theory]
    [InlineData(65_535)]
    [InlineData(65_536)]
    [InlineData(70_009)]
    [InlineData(1_048_576)]
    public void ReadsShortAndExtendedLengths(int length)
    {
        byte[] payload = Enumerable.Repeat((byte)'x', length).ToArray();
        using var stream = new MemoryStream(new MsiFixture(strings: ["K"u8.ToArray(), payload]).Write());
        var result = MsiPropertyReader.Read(stream);
        Assert.Equal(length, result.Properties["K"].Length);
        Assert.All(result.Properties["K"], character => Assert.Equal('x', character));
    }

    [Theory]
    [InlineData("absent", MsiReadStatus.MissingPropertyTable, TableAbsent)]
    [InlineData("absent-with-empty-declarations", MsiReadStatus.MissingPropertyTable, TableAbsent)]
    [InlineData("no-physical-stream", MsiReadStatus.Success, None)]
    [InlineData("physical-empty", MsiReadStatus.Success, None)]
    [InlineData("orphan-data", MsiReadStatus.Malformed, TableDeclarations)]
    [InlineData("orphan-schema", MsiReadStatus.Malformed, TableDeclarations)]
    [InlineData("no-schema", MsiReadStatus.Unsupported, PropertySchema)]
    [InlineData("duplicate-declaration", MsiReadStatus.Malformed, TableDeclarations)]
    [InlineData("truncated-declaration", MsiReadStatus.Malformed, TableDeclarations)]
    [InlineData("null-declaration", MsiReadStatus.Malformed, TableDeclarations)]
    [InlineData("bad-declaration-reference", MsiReadStatus.Malformed, StringReference)]
    [InlineData("column-stream-alignment", MsiReadStatus.Malformed, PropertySchema)]
    [InlineData("null-column-name", MsiReadStatus.Malformed, PropertySchema)]
    [InlineData("wrong-type", MsiReadStatus.Unsupported, PropertySchema)]
    [InlineData("wrong-column-name", MsiReadStatus.Unsupported, PropertySchema)]
    [InlineData("duplicate-column-number", MsiReadStatus.Malformed, PropertySchema)]
    [InlineData("zero-column-number", MsiReadStatus.Malformed, PropertySchema)]
    [InlineData("gapped-column-number", MsiReadStatus.Malformed, PropertySchema)]
    [InlineData("missing-pool", MsiReadStatus.Malformed, MissingMetadata)]
    [InlineData("missing-data", MsiReadStatus.Malformed, MissingMetadata)]
    [InlineData("truncated-pool", MsiReadStatus.Malformed, StringPool)]
    [InlineData("incomplete-extended-entry", MsiReadStatus.Malformed, StringPool)]
    [InlineData("truncated-data", MsiReadStatus.Malformed, StringPool)]
    [InlineData("extra-data", MsiReadStatus.Malformed, StringPool)]
    [InlineData("non-ascii", MsiReadStatus.Malformed, StringPool)]
    [InlineData("bad-utf8", MsiReadStatus.Malformed, StringPool)]
    [InlineData("unknown-code-page", MsiReadStatus.Unsupported, CodePage)]
    [InlineData("row-alignment", MsiReadStatus.Malformed, PropertyRows)]
    [InlineData("null-key", MsiReadStatus.Malformed, NullProperty)]
    [InlineData("null-value", MsiReadStatus.Malformed, NullProperty)]
    [InlineData("outside-pool", MsiReadStatus.Malformed, StringReference)]
    [InlineData("sparse-index", MsiReadStatus.Malformed, StringReference)]
    [InlineData("duplicate-key", MsiReadStatus.Malformed, DuplicateProperty)]
    public void RejectsDamagedOrUnsupportedMetadataWithoutReturningPartialResults(
        string variant, MsiReadStatus status, MsiDiagnosticCode diagnostic)
    {
        var fixture = new MsiFixture(sparseSlots: variant == "sparse-index" ? 1 : 0);
        var streams = fixture.Streams;
        switch (variant)
        {
            case "absent":
            case "absent-with-empty-declarations":
                streams.Remove("_Tables");
                streams.Remove("_Columns");
                streams.Remove("Property");
                if (variant == "absent-with-empty-declarations")
                    streams["_Tables"] = [];
                break;
            case "no-physical-stream": streams.Remove("Property"); break;
            case "physical-empty": streams["Property"] = []; break;
            case "orphan-data": streams.Remove("_Tables"); streams.Remove("_Columns"); break;
            case "orphan-schema": streams.Remove("_Tables"); streams.Remove("Property"); break;
            case "no-schema": streams.Remove("_Columns"); break;
            case "duplicate-declaration": streams["_Tables"] = MsiFixture.Refs(2, 1, 1); break;
            case "truncated-declaration": streams["_Tables"] = [1]; break;
            case "null-declaration": streams["_Tables"] = [0, 0]; break;
            case "bad-declaration-reference": streams["_Tables"] = MsiFixture.Refs(2, 99); break;
            case "column-stream-alignment": streams["_Columns"] = streams["_Columns"][..^1]; break;
            case "null-column-name": streams["_Columns"][8] = 0; break;
            case "wrong-type": streams["_Columns"] = MsiFixture.Columns(2, 0, firstType: 0x2948); break;
            case "wrong-column-name": streams["_Columns"][8] = 3; break;
            case "duplicate-column-number": streams["_Columns"] = MsiFixture.Columns(2, 0, secondNumber: 1); break;
            case "zero-column-number": streams["_Columns"] = MsiFixture.Columns(2, 0, firstNumber: 0); break;
            case "gapped-column-number": streams["_Columns"] = MsiFixture.Columns(2, 0, secondNumber: 3); break;
            case "missing-pool": streams.Remove("_StringPool"); break;
            case "missing-data": streams.Remove("_StringData"); break;
            case "truncated-pool": streams["_StringPool"] = streams["_StringPool"][..^1]; break;
            case "incomplete-extended-entry": streams["_StringPool"][^4] = 0; break;
            case "truncated-data": streams["_StringData"] = streams["_StringData"][..^1]; break;
            case "extra-data": streams["_StringData"] = [.. streams["_StringData"], 0]; break;
            case "non-ascii": streams["_StringData"][^1] = 0x80; break;
            case "bad-utf8":
                BinaryPrimitives.WriteUInt32LittleEndian(streams["_StringPool"], 65001);
                streams["_StringData"][^1] = 0xC0;
                break;
            case "unknown-code-page": BinaryPrimitives.WriteUInt32LittleEndian(streams["_StringPool"], 437); break;
            case "row-alignment": streams["Property"] = [1, 0, 0]; break;
            case "null-key": streams["Property"] = MsiFixture.Refs(2, 0, 5); break;
            case "null-value": streams["Property"] = MsiFixture.Refs(2, 4, 0); break;
            case "outside-pool": streams["Property"] = MsiFixture.Refs(2, 4, 99); break;
            case "sparse-index": streams["Property"] = MsiFixture.Refs(2, 1, 6); break;
            case "duplicate-key": streams["Property"] = MsiFixture.Refs(2, 4, 4, 5, 2); break;
            default: throw new ArgumentException("Unknown control", nameof(variant));
        }

        byte[] bytes = fixture.Write();
        byte[] original = bytes.ToArray();
        using var stream = new ObservedStream(bytes);
        var result = MsiPropertyReader.Read(stream);
        Assert.Equal(status, result.Status);
        Assert.Equal(diagnostic, result.DiagnosticCode);
        Assert.Empty(result.Properties);
        Assert.Equal(original, bytes);
        Assert.True(stream.Open);
    }

    [Fact]
    public async Task IndependentReadsCanShareOptions()
    {
        byte[] bytes = new MsiFixture().Write();
        var options = new MsiReadOptions();
        var tasks = Enumerable.Range(0, 12).Select(_ => Task.Run(() =>
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return MsiPropertyReader.Read(stream, options);
        }));

        Assert.All(await Task.WhenAll(tasks), result => Assert.Equal("  Example [Untouched]\t ", result.Properties["ProductName"]));
    }
}
