namespace KeelMatrix.MsiProperties.Tests;

internal sealed class ObservedStream(byte[] bytes) : Stream
{
    private readonly MemoryStream inner = new(bytes, writable: true);

    internal bool Open { get; private set; } = true;
    internal int Operations { get; private set; }
    internal long RequestedBytes { get; private set; }
    internal List<(long Start, int Count)> Reads { get; } = [];
    internal Action<string>? OnOperation { get; init; }
    internal Action<long>? AfterSeek { get; init; }
    internal int ReadSize { get; init; } = int.MaxValue;
    internal bool ReturnEarlyEof { get; init; }

    public override bool CanRead => Open;
    public override bool CanSeek => Open;
    public override bool CanWrite => Open;
    public override long Length { get { Observe("Length"); return inner.Length; } }
    public override long Position
    {
        get { Observe("Position.get"); return inner.Position; }
        set { Observe("Position.set"); inner.Position = value; }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        Observe("Seek");
        long destination = inner.Seek(offset, origin);
        AfterSeek?.Invoke(destination);
        return destination;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObserveRead(count);
        return ReturnEarlyEof ? 0 : inner.Read(buffer, offset, Math.Min(ReadSize, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ObserveRead(buffer.Length);
        return ReturnEarlyEof ? 0 : inner.Read(buffer[..Math.Min(ReadSize, buffer.Length)]);
    }

    private void ObserveRead(int count)
    {
        Observe("Read");
        RequestedBytes += count;
        Reads.Add((inner.Position, count));
    }

    private void Observe(string operation)
    {
        Operations++;
        OnOperation?.Invoke(operation);
    }

    public override void Flush() => throw new InvalidOperationException("Unexpected flush");
    public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Unexpected write");
    public override void SetLength(long value) => throw new InvalidOperationException("Unexpected resize");

    protected override void Dispose(bool disposing)
    {
        Open = false;
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }
}
