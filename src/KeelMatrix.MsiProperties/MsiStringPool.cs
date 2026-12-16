using System.Buffers.Binary;
using System.Text;

namespace KeelMatrix.MsiProperties;

internal sealed class MsiStringPool(int referenceWidth)
{
    private readonly List<string?> values = [null];

    internal int Count => values.Count;

    internal static (int CodePage, int ReferenceWidth) ReadHeader(byte[] pool)
    {
        if (pool.Length < 4 || pool.Length % 4 != 0)
            throw ReadFailure.Malformed(MsiDiagnosticCode.StringPool);

        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(pool);
        return ((int)(flags & 0x7FFF_FFFF), (flags & 0x8000_0000) == 0 ? 2 : 3);
    }

    internal static Encoding SelectEncoding(int codePage) => codePage switch
    {
        0 => StrictAscii(),
        1251 or 1252 => CodePagesEncodingProvider.Instance.GetEncoding(
            codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!,
        65001 => new UTF8Encoding(false, true),
        _ => throw ReadFailure.Unsupported(MsiDiagnosticCode.CodePage),
    };

    private static Encoding StrictAscii()
    {
        var encoding = (Encoding)Encoding.ASCII.Clone();
        encoding.DecoderFallback = DecoderFallback.ExceptionFallback;
        return encoding;
    }

    internal void Decode(
        byte[] pool, byte[] data, Encoding encoding, MsiReadOptions options, CancellationToken cancellationToken)
    {
        int dataOffset = 0;
        for (int offset = 4; offset < pool.Length; offset += 4)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (values.Count - 1 == options.MaxStringPoolEntries)
                throw ReadFailure.Limit(MsiDiagnosticCode.PoolEntryLimit);

            uint length = BinaryPrimitives.ReadUInt16LittleEndian(pool.AsSpan(offset));
            if (length == 0)
            {
                if (BinaryPrimitives.ReadUInt16LittleEndian(pool.AsSpan(offset + 2)) == 0)
                {
                    values.Add(null); // Unused slot. It still occupies one reference index.
                    continue;
                }

                // A zero short length with a nonzero count is followed by a 32-bit length.
                // The second record belongs to the same reference index.
                offset += 4;
                if (offset == pool.Length)
                    throw ReadFailure.Malformed(MsiDiagnosticCode.StringPool);

                length = BinaryPrimitives.ReadUInt32LittleEndian(pool.AsSpan(offset));
            }

            if (length > options.MaxStringBytes)
                throw ReadFailure.Limit(MsiDiagnosticCode.StringLimit);
            if (length > data.Length - dataOffset)
                throw ReadFailure.Malformed(MsiDiagnosticCode.StringPool);

            try
            {
                values.Add(encoding.GetString(data, dataOffset, (int)length));
            }
            catch (DecoderFallbackException)
            {
                throw ReadFailure.Malformed(MsiDiagnosticCode.StringPool);
            }

            dataOffset = checked(dataOffset + (int)length);
        }

        if (dataOffset != data.Length)
            throw ReadFailure.Malformed(MsiDiagnosticCode.StringPool);
    }

    internal string GetString(byte[] table, int offset, MsiDiagnosticCode nullDiagnostic)
        => GetString(table, offset, nullDiagnostic, out _);

    internal string GetString(byte[] table, int offset, MsiDiagnosticCode nullDiagnostic, out int id)
    {
        id = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(offset));
        if (referenceWidth == 3)
            id |= table[offset + 2] << 16;

        if (id == 0)
            throw ReadFailure.Malformed(nullDiagnostic);
        if (id >= values.Count || values[id] is not string value)
            throw ReadFailure.Malformed(MsiDiagnosticCode.StringReference);

        return value;
    }
}
