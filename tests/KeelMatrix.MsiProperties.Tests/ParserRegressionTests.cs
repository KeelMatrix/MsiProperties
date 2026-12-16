using System.Buffers.Binary;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class ParserRegressionTests
{
    [Theory]
    [InlineData(512)]
    [InlineData(4096)]
    public void ChecksTheRootObjectBeforeApplyingTheMsiClassCheck(int sectorSize)
    {
        foreach (bool msiClass in new[] { true, false })
        {
            var fixture = new MsiFixture { Version = sectorSize == 512 ? OpenMcdf.Version.V3 : OpenMcdf.Version.V4 };
            if (!msiClass)
                fixture.ClassId = Guid.Empty;

            byte[] bytes = fixture.Write();
            int directory = checked((int)(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(48)) + 1) * sectorSize);
            foreach (byte kind in new byte[] { 5, 0, 1, 2, 3 })
            {
                bytes[directory + 66] = kind;
                using var stream = new ObservedStream(bytes) { ReadSize = 13 };
                var result = MsiPropertyReader.Read(stream);
                var expected = msiClass ? MsiReadStatus.Success : MsiReadStatus.Unsupported;
                Assert.Equal(kind == 5 ? expected : MsiReadStatus.Malformed, result.Status);
                if (result.Status != MsiReadStatus.Success)
                    Assert.Empty(result.Properties);
                Assert.True(stream.Open);
            }
        }
    }

    [Theory]
    [InlineData("text", MsiReadStatus.Unsupported, false)]
    [InlineData("text", MsiReadStatus.Unsupported, true)]
    [InlineData("eof", MsiReadStatus.Malformed, false)]
    [InlineData("invalid", MsiReadStatus.Malformed, false)]
    [InlineData("missing", MsiReadStatus.MissingPropertyTable, false)]
    [InlineData("length", MsiReadStatus.LimitExceeded, false)]
    [InlineData("read-limit", MsiReadStatus.LimitExceeded, false)]
    [InlineData("valid", MsiReadStatus.Success, false)]
    public void ObservesCancellationOnTheLastHostOperation(string inputKind, MsiReadStatus normal, bool shortReads)
    {
        var fixture = new MsiFixture();
        if (inputKind == "missing")
        {
            fixture.Streams.Remove("_Tables");
            fixture.Streams.Remove("_Columns");
            fixture.Streams.Remove("Property");
        }

        byte[] bytes = inputKind == "text" ? "Plain text"u8.ToArray() : fixture.Write();
        if (inputKind == "invalid")
            bytes[28] = 0;

        var options = inputKind switch
        {
            "length" => new MsiReadOptions(maxContainerBytes: 1),
            "read-limit" => new MsiReadOptions(maxReadBytes: 8),
            _ => new MsiReadOptions(),
        };
        int readSize = shortReads ? 2 : int.MaxValue;
        bool earlyEof = inputKind == "eof";
        using var control = new ObservedStream(bytes) { ReadSize = readSize, ReturnEarlyEof = earlyEof };
        Assert.Equal(normal, MsiPropertyReader.Read(control, options).Status);

        byte[] original = bytes.ToArray();
        using var source = new CancellationTokenSource();
        int operations = 0;
        using var stream = new ObservedStream(bytes)
        {
            ReadSize = readSize,
            ReturnEarlyEof = earlyEof,
            OnOperation = _ => { if (++operations == control.Operations) source.Cancel(); },
        };
        var error = Assert.Throws<OperationCanceledException>(() => MsiPropertyReader.Read(stream, options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(original, bytes);
        Assert.True(stream.Open);
    }

    [Fact]
    public void KeepsTheOriginalIoExceptionWhenAnOperationAlsoCancels()
    {
        var fault = new EndOfStreamException("Caller read failed");
        using var source = new CancellationTokenSource();
        using var input = new ObservedStream(new MsiFixture().Write())
        {
            OnOperation = operation =>
            {
                if (operation == "Read")
                {
                    source.Cancel();
                    throw fault;
                }
            },
        };
        Assert.Same(fault, Assert.Throws<EndOfStreamException>(() => MsiPropertyReader.Read(input, cancellationToken: source.Token)));
        Assert.True(input.Open);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    public void ResolvesRepeatedAndEqualCatalogNamesByOrdinalText(int width, bool declared)
    {
        const int unrelatedRows = 5_000;
        byte[] longName = Enumerable.Repeat((byte)'X', 80_000).ToArray();
        var fixture = new MsiFixture(width: width, strings: ["Key"u8.ToArray(), "Value"u8.ToArray(), longName, longName]);
        if (declared)
            fixture.Streams["_Tables"] = MsiFixture.Refs(width, 1, 6);

        // References 6 and 7 hold identical names. Only reference 6 is declared.
        int[] tableIds = [1, 1, .. Enumerable.Range(0, unrelatedRows).Select(row => row % 2 == 0 ? 7 : 6)];
        int[] numbers = [0x8001, 0x8002, .. Enumerable.Repeat(0x8001, unrelatedRows)];
        int[] names = [1, 2, .. Enumerable.Repeat(3, unrelatedRows)];
        int[] types = [0xAD48, 0x8F00, .. Enumerable.Repeat(0x8F00, unrelatedRows)];
        fixture.Streams["_Columns"] = MsiFixture.Refs(width, tableIds)
            .Concat(MsiFixture.Refs(2, numbers))
            .Concat(MsiFixture.Refs(width, names))
            .Concat(MsiFixture.Refs(2, types)).ToArray();

        using var input = new ObservedStream(fixture.Write());
        var result = MsiPropertyReader.Read(input);
        if (declared)
        {
            Assert.Equal(MsiReadStatus.Success, result.Status);
            Assert.Equal("Value", result.Properties["Key"]);
        }
        else
        {
            Assert.Equal(MsiDiagnosticCode.TableDeclarations, result.DiagnosticCode);
            Assert.Empty(result.Properties);
        }
    }

    [Fact]
    public void BoundsAggregateAllocationOnDeterministicShortAndPartialContainers()
    {
        byte[] bytes = new MsiFixture().Write();
        using var warm = new MemoryStream(bytes);
        Assert.Equal(MsiReadStatus.Success, MsiPropertyReader.Read(warm).Status);
        long initial = GC.GetAllocatedBytesForCurrentThread();
        var lower = new MsiReadOptions(maxStreamOperations: 300, maxReadBytes: 2_048);
        var prefixes = Enumerable.Range(0, bytes.Length)
            .Where(length => length % 13 == 0 || length % 512 is 0 or 1 or 511);
        foreach (int length in prefixes)
        {
            using var normal = new MemoryStream(bytes, 0, length, writable: false);
            using var limited = new MemoryStream(bytes, 0, length, writable: false);
            Assert.NotEqual(MsiReadStatus.Success, MsiPropertyReader.Read(normal).Status);
            Assert.Empty(MsiPropertyReader.Read(limited, lower).Properties);
            Assert.True(normal.CanRead && limited.CanRead);
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - initial, 0, 8 * 1024 * 1024);
    }
}
