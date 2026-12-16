using System.Buffers.Binary;
using OpenMcdf;

namespace KeelMatrix.MsiProperties;

internal sealed class PropertyMetadata(MsiReadOptions options, CancellationToken cancellationToken)
{
    private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz._";
    private const string Property = "Property";

    private int? codePage;
    private int? referenceWidth;

    internal MsiReadResult Result(
        MsiReadStatus status, MsiDiagnosticCode diagnostic, SortedDictionary<string, string>? properties = null) =>
        new(status, diagnostic, codePage, referenceWidth, properties);

    internal SortedDictionary<string, string> Read(RootStorage root)
    {
        byte[] poolBytes = ReadMetadata(root, "_StringPool") ?? throw ReadFailure.Malformed(MsiDiagnosticCode.MissingMetadata);
        (int page, int width) = MsiStringPool.ReadHeader(poolBytes);
        codePage = page;
        referenceWidth = width;
        var encoding = MsiStringPool.SelectEncoding(page);

        byte[] data = ReadMetadata(root, "_StringData") ?? throw ReadFailure.Malformed(MsiDiagnosticCode.MissingMetadata);
        var pool = new MsiStringPool(width);
        pool.Decode(poolBytes, data, encoding, options, cancellationToken);

        var declarations = ReadDeclarations(ReadMetadata(root, "_Tables") ?? [], pool, width);
        var columns = ReadColumns(ReadMetadata(root, "_Columns") ?? [], declarations, pool, width);
        string streamName = EncodeStreamName(Property);
        bool hasPropertyData = root.TryGetEntryInfo(streamName, out EntryInfo entry);
        if (!declarations.Contains(Property))
        {
            if (columns.Count != 0 || hasPropertyData)
                throw ReadFailure.Malformed(MsiDiagnosticCode.TableDeclarations);

            throw new ReadFailure(MsiReadStatus.MissingPropertyTable, MsiDiagnosticCode.TableAbsent);
        }

        ValidateSchema(columns);
        var properties = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!hasPropertyData)
            return properties;

        int length = CheckedMetadataLength(entry);
        int rows = GetRowCount(length, 2 * width, MsiDiagnosticCode.PropertyRows);
        if (rows > options.MaxProperties)
            throw ReadFailure.Limit(MsiDiagnosticCode.PropertyRowLimit);

        byte[] bytes = ReadStream(root, streamName, length);
        int valueColumn = checked(rows * width);
        for (int index = 0; index < valueColumn; index += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string key = pool.GetString(bytes, index, MsiDiagnosticCode.NullProperty);
            string value = pool.GetString(bytes, valueColumn + index, MsiDiagnosticCode.NullProperty);
            if (properties.ContainsKey(key))
                throw ReadFailure.Malformed(MsiDiagnosticCode.DuplicateProperty);

            properties.Add(key, value);
        }

        return properties;
    }

    private HashSet<string> ReadDeclarations(byte[] tables, MsiStringPool pool, int width)
    {
        GetRowCount(tables.Length, width, MsiDiagnosticCode.TableDeclarations);
        var declarations = new HashSet<string>(StringComparer.Ordinal);
        for (int offset = 0; offset < tables.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = pool.GetString(tables, offset, MsiDiagnosticCode.TableDeclarations);
            if (name.Length == 0 || !declarations.Add(name))
                throw ReadFailure.Malformed(MsiDiagnosticCode.TableDeclarations);
        }

        return declarations;
    }

    private Dictionary<int, (string Name, int Type)> ReadColumns(
        byte[] columns, HashSet<string> declarations, MsiStringPool pool, int width)
    {
        int rows = GetRowCount(columns.Length, 2 * width + 4, MsiDiagnosticCode.PropertySchema);
        int numbers = checked(rows * width);
        int names = checked(numbers + rows * 2);
        int types = checked(names + rows * width);
        var propertyColumns = new Dictionary<int, (string Name, int Type)>();
        // Resolve each pool slot once. Equal names may occupy separate slots.
        var tableKinds = new TableKind[pool.Count];
        for (int row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string table = pool.GetString(columns, row * width, MsiDiagnosticCode.TableDeclarations, out int tableId);
            string name = pool.GetString(columns, names + row * width, MsiDiagnosticCode.PropertySchema);
            if (tableKinds[tableId] == TableKind.Unchecked)
            {
                if (table.Length == 0 || !declarations.Contains(table))
                    throw ReadFailure.Malformed(MsiDiagnosticCode.TableDeclarations);

                tableKinds[tableId] = table == Property ? TableKind.Property : TableKind.Other;
            }

            if (tableKinds[tableId] != TableKind.Property)
                continue;

            int number = ReadMsiInteger(columns, numbers + row * 2);
            int type = ReadMsiInteger(columns, types + row * 2);
            if (number <= 0 || type == -32768 || name.Length == 0 || propertyColumns.ContainsKey(number))
                throw ReadFailure.Malformed(MsiDiagnosticCode.PropertySchema);

            propertyColumns.Add(number, (name, type));
        }

        return propertyColumns;
    }

    private enum TableKind : byte
    {
        Unchecked,
        Other,
        Property,
    }

    private static void ValidateSchema(Dictionary<int, (string Name, int Type)> columns)
    {
        foreach (int number in columns.Keys)
        {
            if (number > columns.Count)
                throw ReadFailure.Malformed(MsiDiagnosticCode.PropertySchema);
        }

        if (columns.Count != 2 || columns[1] != ("Property", 0x2D48) || columns[2] != ("Value", 0x0F00))
            throw ReadFailure.Unsupported(MsiDiagnosticCode.PropertySchema);
    }

    private byte[]? ReadMetadata(RootStorage root, string table)
    {
        string streamName = EncodeStreamName(table);
        return root.TryGetEntryInfo(streamName, out EntryInfo entry)
            ? ReadStream(root, streamName, CheckedMetadataLength(entry))
            : null;
    }

    private int CheckedMetadataLength(EntryInfo entry)
    {
        if (entry.Type != EntryType.Stream || entry.Length < 0)
            throw ReadFailure.Malformed(MsiDiagnosticCode.ContainerData);
        if (entry.Length > options.MaxMetadataStreamBytes)
            throw ReadFailure.Limit(MsiDiagnosticCode.MetadataLimit);

        return checked((int)entry.Length);
    }

    private static byte[] ReadStream(RootStorage root, string streamName, int length)
    {
        using var stream = root.OpenStream(streamName);
        var bytes = new byte[length];
        MsiPropertyReader.ReadExactly(stream, bytes, 0, bytes.Length);
        return bytes;
    }

    private static int ReadMsiInteger(byte[] columns, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(columns.AsSpan(offset)) - 0x8000;

    private static int GetRowCount(int length, int rowSize, MsiDiagnosticCode diagnostic)
    {
        if (length % rowSize != 0)
            throw ReadFailure.Malformed(diagnostic);

        return length / rowSize;
    }

    private static string EncodeStreamName(string table)
    {
        // MSI database stream names pack two base-64 alphabet indices into one UTF-16 code unit.
        var result = new char[1 + (table.Length + 1) / 2];
        result[0] = '\u4840';
        int index = 0;
        for (; index + 1 < table.Length; index += 2)
        {
            int low = Alphabet.IndexOf(table[index]);
            int high = Alphabet.IndexOf(table[index + 1]);
            result[1 + index / 2] = (char)(0x3800 + (high << 6) + low);
        }

        if (index < table.Length)
            result[result.Length - 1] = (char)(0x4800 + Alphabet.IndexOf(table[index]));

        return new string(result);
    }
}
