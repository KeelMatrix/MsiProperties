using System.Buffers.Binary;
using OpenMcdf;

namespace KeelMatrix.MsiProperties;

/// <summary>Reads authored values from an MSI package's standard Property table.</summary>
public static class MsiPropertyReader
{
    private static readonly Guid PackageClass = new("000C1084-0000-0000-C000-000000000046");
    private static readonly byte[] Signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly MsiReadOptions DefaultOptions = new();

    /// <summary>Reads the MSI container starting at absolute offset zero.</summary>
    /// <param name="input">A readable, seekable stream with a stable length and unchanged bytes. Keep it exclusively available during this call.</param>
    /// <param name="options">Optional, lower resource ceilings for this read.</param>
    /// <param name="cancellationToken">Cancels between synchronous stream operations and during metadata processing.</param>
    /// <returns>The complete ordinal map on success, or an explicit outcome with no properties.</returns>
    /// <remarks>The caller retains ownership. The stream stays open and its final position is unspecified. Caller I/O errors propagate unchanged. Cancellation cannot interrupt a synchronous stream method.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream does not report readable and seekable capabilities or reports a negative length.</exception>
    /// <exception cref="NotSupportedException">The stream does not provide a length.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the read.</exception>
    public static MsiReadResult Read(
        Stream input, MsiReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (input is null)
            throw new ArgumentNullException(nameof(input));
        if (!input.CanRead || !input.CanSeek)
            throw new ArgumentException("The input must be readable and seekable.", nameof(input));

        options ??= DefaultOptions;
        using var stream = new BudgetedReadStream(input, options, cancellationToken);
        var metadata = new PropertyMetadata(options, cancellationToken);

        try
        {
            long length = stream.Length;
            if (length < 0)
                throw new ArgumentException("The input length must be nonnegative.", nameof(input));
            if (length > options.MaxContainerBytes)
                throw ReadFailure.Limit(MsiDiagnosticCode.ContainerLimit);

            ValidateContainerStart(stream, length);
            stream.Position = 0;
            using var root = RootStorage.Open(stream, StorageModeFlags.StrictValidation | StorageModeFlags.LeaveOpen);
            if (root.CLSID != PackageClass)
                throw ReadFailure.Unsupported(MsiDiagnosticCode.NotMsiPackage);

            var properties = metadata.Read(root);
            cancellationToken.ThrowIfCancellationRequested();
            return metadata.Result(MsiReadStatus.Success, MsiDiagnosticCode.None, properties);
        }
        catch (ReadFailure failure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return metadata.Result(failure.Status, failure.Diagnostic);
        }
        catch (Exception error) when (!ReferenceEquals(error, stream.HostFailure) && IsContainerError(error))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return metadata.Result(MsiReadStatus.Malformed, MsiDiagnosticCode.ContainerData);
        }
    }

    private static bool IsContainerError(Exception error) =>
        error is FileFormatException or IOException
        // OpenMcdf 3.4.0 reports an invalid FAT sector index through this argument.
        || error is ArgumentOutOfRangeException { ParamName: "value" };

    private static void ValidateContainerStart(Stream stream, long length)
    {
        var header = new byte[52];
        int signatureLength = (int)Math.Min(Signature.Length, length);
        if (signatureLength != 0)
        {
            stream.Position = 0;
            ReadExactly(stream, header, 0, signatureLength);
        }

        if (signatureLength != Signature.Length || !header.AsSpan(0, signatureLength).SequenceEqual(Signature))
            throw ReadFailure.Unsupported(MsiDiagnosticCode.NotMsiPackage);

        const int layoutEnd = 34;
        if (length < layoutEnd)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);

        ReadExactly(stream, header, Signature.Length, layoutEnd - Signature.Length);
        int version = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(26));
        int shift = version switch
        {
            3 => 9,
            4 => 12,
            _ => throw ReadFailure.Unsupported(MsiDiagnosticCode.ContainerVersion),
        };
        int sectorSize = 1 << shift;
        if (BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28)) != 0xFFFE
            || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30)) != shift
            || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32)) != 6
            || length < 2L * sectorSize || length % sectorSize != 0)
        {
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);
        }

        // The first directory entry must be the root storage. OpenMcdf projects it as Storage.
        ReadExactly(stream, header, layoutEnd, header.Length - layoutEnd);
        uint directorySector = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(48));
        if (directorySector >= length / sectorSize - 1)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);

        const int objectTypeOffset = 66;
        stream.Position = (directorySector + 1L) * sectorSize + objectTypeOffset;
        ReadExactly(stream, header, 0, 1);
        if (header[0] != 5)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);
    }

    internal static void ReadExactly(Stream input, byte[] bytes, int offset, int count)
    {
        int end = checked(offset + count);
        while (offset < end)
        {
            int read = input.Read(bytes, offset, end - offset);
            if (read == 0)
                throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);

            offset += read;
        }
    }
}
