namespace KeelMatrix.MsiProperties;

internal sealed class BudgetedReadStream(
    Stream input, MsiReadOptions options, CancellationToken cancellationToken) : Stream
{
    private long remainingOperations = options.MaxStreamOperations;
    private long remainingReadBytes = options.MaxReadBytes;
    private long length;
    private long position;

    // Keep the original exception and stack when a host failure could be mistaken for CFB damage.
    internal Exception? HostFailure { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;

    public override long Length
    {
        get
        {
            CountOperation();
            try { return length = input.Length; }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
    }

    public override long Position
    {
        get
        {
            CountOperation();
            try { return position = input.Position; }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
        set
        {
            CountOperation();
            CheckPhysicalPosition(value);
            try
            {
                input.Position = value;
                position = value;
            }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        CountOperation();
        long start = origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => position,
            SeekOrigin.End => length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        // The cursor can land at EOF. Compare offsets before dispatch to avoid overflow.
        if (offset < -start || offset > length - start)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);

        try { return position = input.Seek(offset, origin); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        CountRead(count);
        int read;
        try { read = input.Read(buffer, offset, count); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
        position += read;
        return read;
    }

#if NET8_0_OR_GREATER
    public override int Read(Span<byte> buffer)
    {
        CountRead(buffer.Length);
        int read;
        try { read = input.Read(buffer); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
        position += read;
        return read;
    }
#endif

    // Neither flushing nor disposing the facade forwards anything to the caller.
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private bool MarkHostFailure(Exception error)
    {
        HostFailure = error;
        return false;
    }

    private void CountOperation()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (remainingOperations == 0)
            throw ReadFailure.Limit(MsiDiagnosticCode.StreamOperationLimit);

        remainingOperations--;
    }

    private void CheckPhysicalPosition(long value)
    {
        if (value < 0 || value > length)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);
    }

    private void CountRead(int count)
    {
        CountOperation();
        if (position < 0 || position > length || count > length - position)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);
        if (count > remainingReadBytes)
            throw ReadFailure.Limit(MsiDiagnosticCode.ReadByteLimit);

        remainingReadBytes -= count;
    }
}
