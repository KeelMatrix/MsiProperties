using System.Text;
using OpenMcdf;
using Version = OpenMcdf.Version;

namespace KeelMatrix.MsiProperties.Tests;

// These metadata-only controls are valid CFB containers and do not represent installable programs.
internal sealed class MsiFixture
{
    private static readonly Dictionary<string, string> StreamNames = new()
    {
        ["_StringPool"] = "\u4840\u3f3f\u4577\u446c\u3e6a\u44b2\u482f",
        ["_StringData"] = "\u4840\u3f3f\u4577\u446c\u3b6a\u45e4\u4824",
        ["_Tables"] = "\u4840\u3f7f\u4164\u422f\u4836",
        ["_Columns"] = "\u4840\u3b3f\u43f2\u4438\u45b1",
        ["Property"] = "\u4840\u4559\u44f2\u4568\u4737",
    };

    internal Dictionary<string, byte[]> Streams { get; } = new();
    internal Version Version { get; set; } = Version.V3;
    internal Guid ClassId { get; set; } = new("000C1084-0000-0000-C000-000000000046");

    internal MsiFixture(
        int page = 0, int width = 2, int sparseSlots = 0,
        byte[][]? strings = null, int[]? keys = null, int[]? values = null)
    {
        strings ??= ["ProductName"u8.ToArray(), "  Example [Untouched]\t "u8.ToArray()];
        keys ??= [4];
        values ??= [5];

        using var pool = new MemoryStream();
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(pool);
        writer.Write((uint)page | (width == 3 ? 0x80000000u : 0));
        for (int index = 0; index < sparseSlots; index++)
            writer.Write(0u);

        foreach (byte[] bytes in new[] { "Property"u8.ToArray(), "Value"u8.ToArray(), "Other"u8.ToArray() }.Concat(strings))
        {
            bool extended = bytes.Length is 0 or > ushort.MaxValue;
            writer.Write(extended ? (ushort)0 : (ushort)bytes.Length);
            writer.Write((ushort)1);
            if (extended)
                writer.Write(bytes.Length);

            data.Write(bytes);
        }

        Streams["_StringPool"] = pool.ToArray();
        Streams["_StringData"] = data.ToArray();
        Streams["_Tables"] = Refs(width, sparseSlots + 1);
        Streams["_Columns"] = Columns(width, sparseSlots);
        Streams["Property"] = Refs(width, keys.Concat(values).Select(id => id == 0 ? 0 : id + sparseSlots).ToArray());
    }

    internal static byte[] Columns(int width, int offset, int firstNumber = 1, int secondNumber = 2, int firstType = 0x2D48, int secondType = 0x0F00) =>
        Refs(width, offset + 1, offset + 1)
            .Concat(Refs(2, 0x8000 + firstNumber, 0x8000 + secondNumber))
            .Concat(Refs(width, offset + 1, offset + 2))
            .Concat(Refs(2, 0x8000 + firstType, 0x8000 + secondType))
            .ToArray();

    internal static byte[] Refs(int width, params int[] ids)
    {
        var bytes = new byte[ids.Length * width];
        for (int row = 0; row < ids.Length; row++)
        {
            for (int part = 0; part < width; part++)
                bytes[row * width + part] = (byte)(ids[row] >> (part * 8));
        }

        return bytes;
    }

    internal byte[] Write()
    {
        using var file = new MemoryStream();
        using (var root = RootStorage.Create(file, Version, StorageModeFlags.LeaveOpen))
        {
            root.CLSID = ClassId;
            foreach (var pair in Streams)
            {
                using var stream = root.CreateStream(StreamNames.GetValueOrDefault(pair.Key, pair.Key));
                stream.Write(pair.Value);
            }
        }

        return file.ToArray();
    }
}
