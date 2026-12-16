using System.Reflection;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class PhysicalStreamTests
{
    [Fact]
    public void SetsPositionAtTheLastByteAndAtEndOfFile()
    {
        using var input = new ObservedStream(new byte[16]);
        using var stream = OpenFacade(input, new MsiReadOptions());
        stream.Position = 15;
        Assert.Equal(15, input.Position);
        stream.Position = 16;
        Assert.Equal(16, input.Position);

        int operations = input.Operations;
        foreach (long invalid in new[] { -1L, 17L, long.MinValue, long.MaxValue })
            AssertRejected(() => stream.Position = invalid, MsiDiagnosticCode.ContainerData);
        Assert.Equal(operations, input.Operations);
    }

    [Theory]
    [InlineData(SeekOrigin.Begin, 0)]
    [InlineData(SeekOrigin.Current, 8)]
    [InlineData(SeekOrigin.End, 16)]
    public void BoundsSeekDestinationsBeforeCallerDispatch(SeekOrigin origin, long start)
    {
        using var input = new ObservedStream(new byte[16]);
        using var stream = OpenFacade(input, new MsiReadOptions());
        stream.Position = 8;
        Assert.Equal(15, stream.Seek(15 - start, origin));
        stream.Position = 8;
        Assert.Equal(16, stream.Seek(16 - start, origin));
        Assert.Equal(16, input.Position);

        stream.Position = 8;
        int operations = input.Operations;
        foreach (long invalid in new[] { -1 - start, 17 - start, long.MinValue, long.MaxValue })
            AssertRejected(() => stream.Seek(invalid, origin), MsiDiagnosticCode.ContainerData);
        Assert.Equal(operations, input.Operations);
        Assert.Equal(8, input.Position);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundsReadExtentsAndChargesRequestedBytesAndOperations(bool useSpan)
    {
        byte[] bytes = new byte[16];
        using var input = new ObservedStream(bytes);
        using (var stream = OpenFacade(input, new MsiReadOptions(maxReadBytes: 1, maxStreamOperations: 8)))
        {
            var buffer = new byte[2];
            int Read(int count) => useSpan ? stream.Read(buffer.AsSpan(0, count)) : stream.Read(buffer, 0, count);

            stream.Position = 15;
            AssertRejected(() => Read(2), MsiDiagnosticCode.ContainerData);
            Assert.Empty(input.Reads);
            Assert.Equal(1, Read(1));
            AssertRejected(() => Read(1), MsiDiagnosticCode.ContainerData);
            Assert.Single(input.Reads);
            Assert.Equal(0, Read(0));
            Assert.Equal(new[] { (15L, 1), (16L, 0) }, input.Reads);
            Assert.Equal(1, input.RequestedBytes);

            Assert.Equal(15, stream.Seek(-1, SeekOrigin.End));
            AssertRejected(() => Read(1), MsiDiagnosticCode.ReadByteLimit);
            AssertRejected(() => stream.Seek(0, SeekOrigin.End), MsiDiagnosticCode.StreamOperationLimit);
            Assert.Equal(5, input.Operations);
            Assert.False(stream.CanWrite);
        }

        Assert.True(input.Open);
        Assert.Equal(new byte[16], bytes);
    }

    private static Stream OpenFacade(Stream input, MsiReadOptions options)
    {
        Type facade = typeof(MsiPropertyReader).Assembly.GetType("KeelMatrix.MsiProperties.BudgetedReadStream", throwOnError: true)!;
        var stream = (Stream)Activator.CreateInstance(
            facade, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null, [input, options, CancellationToken.None], culture: null)!;
        Assert.Equal(16, stream.Length);
        return stream;
    }

    private static void AssertRejected(Action operation, MsiDiagnosticCode diagnostic)
    {
        var error = Record.Exception(operation);
        Assert.NotNull(error);
        Assert.Equal("ReadFailure", error.GetType().Name);
        var property = error.GetType().GetProperty("Diagnostic", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.Equal(diagnostic, Assert.IsType<MsiDiagnosticCode>(property.GetValue(error)));
    }
}
