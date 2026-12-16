namespace KeelMatrix.MsiProperties;

internal sealed class BudgetedReadStream(
    Stream input, MsiReadOptions options, CancellationToken cancellationToken) : Stream
{
    private long remainingOperations = options.MaxStreamOperations;
    private long remainingReadBytes = options.MaxReadBytes;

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
            try { return input.Length; }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
    }

    public override long Position
    {
        get
        {
            CountOperation();
            try { return input.Position; }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
        set
        {
            CountOperation();
            try { input.Position = value; }
            catch (Exception error) when (MarkHostFailure(error)) { throw; }
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        CountOperation();
        try { return input.Seek(offset, origin); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        CountRead(count);
        try { return input.Read(buffer, offset, count); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
    }

#if NET8_0_OR_GREATER
    public override int Read(Span<byte> buffer)
    {
        CountRead(buffer.Length);
        try { return input.Read(buffer); }
        catch (Exception error) when (MarkHostFailure(error)) { throw; }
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

    private void CountRead(int count)
    {
        CountOperation();
        if (count > remainingReadBytes)
            throw ReadFailure.Limit(MsiDiagnosticCode.ReadByteLimit);

        remainingReadBytes -= count;
    }
}
