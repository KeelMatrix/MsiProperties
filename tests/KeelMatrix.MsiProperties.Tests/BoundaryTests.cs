using System.Buffers.Binary;
using static KeelMatrix.MsiProperties.MsiDiagnosticCode;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class BoundaryTests
{
    [Fact]
    public void SupportsTheConfiguredBoundaryAndRefusesOnePastIt()
    {
        var fixture = new MsiFixture();
        byte[] bytes = fixture.Write();
        using var measure = new ObservedStream(bytes);
        Assert.Equal(MsiReadStatus.Success, MsiPropertyReader.Read(measure).Status);
        int operations = measure.Operations;
        long readBytes = measure.RequestedBytes;
        int metadata = fixture.Streams.Values.Max(value => value.Length);

        AssertLimit(bytes, limit => new(maxContainerBytes: limit), bytes.Length, ContainerLimit);
        AssertLimit(bytes, limit => new(maxMetadataStreamBytes: (int)limit), metadata, MetadataLimit);
        AssertLimit(bytes, limit => new(maxStringBytes: (int)limit), "  Example [Untouched]\t ".Length, StringLimit);
        AssertLimit(bytes, limit => new(maxStringPoolEntries: (int)limit), 5, PoolEntryLimit);
        AssertLimit(bytes, limit => new(maxProperties: (int)limit), 1, PropertyRowLimit);
        AssertLimit(bytes, limit => new(maxReadBytes: limit), readBytes, ReadByteLimit);
        AssertLimit(bytes, limit => new(maxStreamOperations: limit), operations, StreamOperationLimit);

        using var rejectedRead = new ObservedStream(bytes);
        Assert.Equal(ReadByteLimit, MsiPropertyReader.Read(rejectedRead, new(maxReadBytes: 7)).DiagnosticCode);
        Assert.Empty(rejectedRead.Reads);

        using var rejectedOperation = new ObservedStream(bytes);
        Assert.Equal(StreamOperationLimit, MsiPropertyReader.Read(rejectedOperation, new(maxStreamOperations: 0)).DiagnosticCode);
        Assert.Equal(0, rejectedOperation.Operations);
    }

    [Fact]
    public void EnforcesTheDefaultStringCeilingOnExtendedLengths()
    {
        var fixture = new MsiFixture(strings: ["K"u8.ToArray(), new byte[1_048_577]]);
        using var input = new ObservedStream(fixture.Write());
        var result = MsiPropertyReader.Read(input);
        Assert.Equal(MsiReadStatus.LimitExceeded, result.Status);
        Assert.Equal(StringLimit, result.DiagnosticCode);
        Assert.Empty(result.Properties);
        Assert.True(input.Open);
    }

    [Fact]
    public void UsesTheSpecifiedHardCeilings()
    {
        var options = new MsiReadOptions();
        Assert.Equal(2_147_483_648, options.MaxContainerBytes);
        Assert.Equal(16_777_216, options.MaxMetadataStreamBytes);
        Assert.Equal(1_048_576, options.MaxStringBytes);
        Assert.Equal(1_000_000, options.MaxStringPoolEntries);
        Assert.Equal(65_536, options.MaxProperties);
        Assert.Equal(268_435_456, options.MaxReadBytes);
        Assert.Equal(1_000_000, options.MaxStreamOperations);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxContainerBytes: options.MaxContainerBytes + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxMetadataStreamBytes: options.MaxMetadataStreamBytes + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxStringBytes: options.MaxStringBytes + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxStringPoolEntries: options.MaxStringPoolEntries + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxProperties: options.MaxProperties + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxReadBytes: options.MaxReadBytes + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxStreamOperations: options.MaxStreamOperations + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MsiReadOptions(maxProperties: -1));
    }

    [Theory]
    [InlineData("wrong-signature", MsiReadStatus.Unsupported, NotMsiPackage)]
    [InlineData("wrong-root", MsiReadStatus.Unsupported, NotMsiPackage)]
    [InlineData("unsupported-version", MsiReadStatus.Unsupported, ContainerVersion)]
    [InlineData("byte-order", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("sector-shift", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("minisector-shift", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("truncated-header", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("truncated-sector", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("fat-count", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("fat-cycle", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("minifat-cycle", MsiReadStatus.Malformed, ContainerData)]
    [InlineData("directory-cycle", MsiReadStatus.Malformed, ContainerData)]
    public void ClassifiesContainerBoundaries(string variant, MsiReadStatus status, MsiDiagnosticCode diagnostic)
    {
        var fixture = variant == "minifat-cycle"
            ? new MsiFixture(strings: ["K"u8.ToArray(), new byte[180]])
            : new MsiFixture();
        if (variant == "wrong-root")
            fixture.ClassId = new Guid("000C1082-0000-0000-C000-000000000046");

        byte[] bytes = fixture.Write();
        int directorySector = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(48));
        int directoryOffset = (directorySector + 1) * 512;
        int fatOffset = ((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(76)) + 1) * 512;
        int miniFatOffset = ((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(60)) + 1) * 512;
        switch (variant)
        {
            case "wrong-root": break;
            case "wrong-signature": bytes[0] = 0; break;
            case "unsupported-version": bytes[26] = 5; break;
            case "byte-order": bytes[28] = 0xff; break;
            case "sector-shift": bytes[30] = 12; break;
            case "minisector-shift": bytes[32] = 31; break;
            case "truncated-header": bytes = bytes[..30]; break;
            case "truncated-sector": bytes = bytes[..^1]; break;
            case "fat-count": BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), uint.MaxValue); break;
            case "fat-cycle": BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(fatOffset + directorySector * 4), directorySector); break;
            case "minifat-cycle":
                for (int index = 0; index < 5; index++)
                    BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(miniFatOffset + index * 4), index);
                break;
            case "directory-cycle": BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(directoryOffset + 128 + 68), 1); break;
            default: throw new ArgumentException("Unknown control", nameof(variant));
        }

        byte[] original = bytes.ToArray();
        using var stream = new ObservedStream(bytes);
        var result = MsiPropertyReader.Read(stream, new(maxStreamOperations: 3_000));
        Assert.Equal(status, result.Status);
        Assert.Equal(diagnostic, result.DiagnosticCode);
        Assert.Empty(result.Properties);
        Assert.Equal(original, bytes);
        Assert.True(stream.Open);
    }

    [Theory]
    [InlineData("Length")]
    [InlineData("Position.set")]
    [InlineData("Read")]
    [InlineData("Seek")]
    public void PreservesTheOriginalHostIoFailure(string failingOperation)
    {
        var fault = new EndOfStreamException("Host read failed");
        byte[] bytes = new MsiFixture().Write();
        byte[] original = bytes.ToArray();
        using var input = new ObservedStream(bytes)
        {
            OnOperation = operation => { if (operation == failingOperation) throw fault; },
        };
        Assert.Same(fault, Assert.Throws<EndOfStreamException>(() => MsiPropertyReader.Read(input)));
        Assert.True(input.Open);
        Assert.Equal(original, bytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void ThrowsOnCancellationAndLeavesTheInputOpenAndUnchanged(int cancelAfterOperations)
    {
        using var source = new CancellationTokenSource();
        if (cancelAfterOperations == 0)
            source.Cancel();

        int observed = 0;
        byte[] bytes = new MsiFixture().Write();
        byte[] original = bytes.ToArray();
        using var input = new ObservedStream(bytes)
        {
            OnOperation = _ => { if (++observed == cancelAfterOperations) source.Cancel(); },
        };

        var error = Assert.Throws<OperationCanceledException>(() => MsiPropertyReader.Read(input, cancellationToken: source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(cancelAfterOperations, observed);
        Assert.True(input.Open);
        Assert.Equal(original, bytes);
    }

    [Fact]
    public void IgnoresUnrelatedPayloadBytes()
    {
        var fixture = new MsiFixture();
        fixture.Streams["Application.cab"] = Enumerable.Repeat((byte)0xAC, 40_000).ToArray();
        byte[] bytes = fixture.Write();
        using var input = new ObservedStream(bytes);
        Assert.Equal(MsiReadStatus.Success, MsiPropertyReader.Read(input).Status);
        foreach (var (start, length) in input.Reads)
            Assert.False(bytes.AsSpan((int)start, length).Contains((byte)0xAC));
    }

    private static void AssertLimit(byte[] bytes, Func<long, MsiReadOptions> options, long boundary, MsiDiagnosticCode diagnostic)
    {
        byte[] original = bytes.ToArray();
        using var atLimit = new ObservedStream(bytes);
        Assert.Equal(MsiReadStatus.Success, MsiPropertyReader.Read(atLimit, options(boundary)).Status);
        using var pastLimit = new ObservedStream(bytes);
        var outcome = MsiPropertyReader.Read(pastLimit, options(boundary - 1));
        Assert.Equal(MsiReadStatus.LimitExceeded, outcome.Status);
        Assert.Equal(diagnostic, outcome.DiagnosticCode);
        Assert.Empty(outcome.Properties);
        Assert.True(atLimit.Open);
        Assert.True(pastLimit.Open);
        Assert.Equal(original, bytes);
    }
}
