using System.Reflection;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class PhysicalStreamTests
{
    [Fact]
    public void RejectsMovesAndReadsOutsideTheReportedExtentBeforeCallerDispatch()
    {
        using var input = new ObservedStream(new byte[16]);
        Type facade = typeof(MsiPropertyReader).Assembly.GetType("KeelMatrix.MsiProperties.BudgetedReadStream", throwOnError: true)!;
        using var stream = (Stream)Activator.CreateInstance(
            facade, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null, [input, new MsiReadOptions(), CancellationToken.None], culture: null)!;

        Assert.Equal(16, stream.Length);
        Assert.Equal(15, stream.Seek(-1, SeekOrigin.End));
        int operations = input.Operations;
        var buffer = new byte[2];
        AssertRejected(() => Assert.Equal(2, stream.Read(buffer, 0, 2)));
        AssertRejected(() => Assert.Equal(2, stream.Read(buffer.AsSpan())));
        AssertRejected(() => stream.Position = 16);
        AssertRejected(() => stream.Position = -1);
        AssertRejected(() => stream.Seek(16, SeekOrigin.Begin));
        AssertRejected(() => stream.Seek(1, SeekOrigin.Current));
        AssertRejected(() => stream.Seek(0, SeekOrigin.End));
        AssertRejected(() => stream.Seek(long.MaxValue, SeekOrigin.Current));
        AssertRejected(() => stream.Seek(long.MinValue, SeekOrigin.End));
        Assert.Equal(operations, input.Operations);

        Assert.Equal(1, stream.Read(buffer, 0, 1));
        Assert.Equal(16, stream.Position);
        Assert.Equal(0, stream.Seek(-16, SeekOrigin.Current));
        Assert.Equal(2, stream.Read(buffer.AsSpan()));
        Assert.True(input.Open);
    }

    private static void AssertRejected(Action operation)
    {
        var error = Record.Exception(operation);
        Assert.NotNull(error);
        Assert.Equal("ReadFailure", error.GetType().Name);
    }
}
