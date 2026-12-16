namespace KeelMatrix.MsiProperties;

/// <summary>Immutable ceilings for reading a single MSI container.</summary>
public sealed class MsiReadOptions
{
    private const long DefaultContainerBytes = 2_147_483_648;
    private const int DefaultMetadataStreamBytes = 16_777_216;
    private const int DefaultStringBytes = 1_048_576;
    private const int DefaultStringPoolEntries = 1_000_000;
    private const int DefaultProperties = 65_536;
    private const long DefaultReadBytes = 268_435_456;
    private const long DefaultStreamOperations = 1_000_000;

    /// <summary>Creates a set of limits. Each supplied limit must be between zero and its default, inclusive.</summary>
    /// <param name="maxContainerBytes">Maximum length of the whole container in bytes.</param>
    /// <param name="maxMetadataStreamBytes">Maximum length in bytes of each metadata stream.</param>
    /// <param name="maxStringBytes">Maximum encoded length in bytes of one pool string.</param>
    /// <param name="maxStringPoolEntries">Maximum number of string-pool slots, excluding index zero.</param>
    /// <param name="maxProperties">Maximum number of Property rows.</param>
    /// <param name="maxReadBytes">Maximum sum of the physical read sizes requested, including rereads.</param>
    /// <param name="maxStreamOperations">Maximum number of physical read, seek, length and position operations.</param>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative or exceeds its default.</exception>
    public MsiReadOptions(
        long maxContainerBytes = DefaultContainerBytes,
        int maxMetadataStreamBytes = DefaultMetadataStreamBytes,
        int maxStringBytes = DefaultStringBytes,
        int maxStringPoolEntries = DefaultStringPoolEntries,
        int maxProperties = DefaultProperties,
        long maxReadBytes = DefaultReadBytes,
        long maxStreamOperations = DefaultStreamOperations)
    {
        MaxContainerBytes = Validate(maxContainerBytes, DefaultContainerBytes, nameof(maxContainerBytes));
        MaxMetadataStreamBytes = Validate(maxMetadataStreamBytes, DefaultMetadataStreamBytes, nameof(maxMetadataStreamBytes));
        MaxStringBytes = Validate(maxStringBytes, DefaultStringBytes, nameof(maxStringBytes));
        MaxStringPoolEntries = Validate(maxStringPoolEntries, DefaultStringPoolEntries, nameof(maxStringPoolEntries));
        MaxProperties = Validate(maxProperties, DefaultProperties, nameof(maxProperties));
        MaxReadBytes = Validate(maxReadBytes, DefaultReadBytes, nameof(maxReadBytes));
        MaxStreamOperations = Validate(maxStreamOperations, DefaultStreamOperations, nameof(maxStreamOperations));
    }

    /// <summary>Maximum length of the whole container in bytes.</summary>
    public long MaxContainerBytes { get; }

    /// <summary>Maximum length in bytes of each metadata stream.</summary>
    public int MaxMetadataStreamBytes { get; }

    /// <summary>Maximum encoded length in bytes of one pool string.</summary>
    public int MaxStringBytes { get; }

    /// <summary>Maximum number of string-pool slots, excluding index zero.</summary>
    public int MaxStringPoolEntries { get; }

    /// <summary>Maximum number of Property rows.</summary>
    public int MaxProperties { get; }

    /// <summary>Maximum sum of the physical read sizes requested, including rereads.</summary>
    public long MaxReadBytes { get; }

    /// <summary>Maximum number of physical read, seek, length and position operations.</summary>
    public long MaxStreamOperations { get; }

    private static T Validate<T>(T value, T ceiling, string parameter) where T : struct, IComparable<T>
    {
        if (value.CompareTo(default) < 0 || value.CompareTo(ceiling) > 0)
            throw new ArgumentOutOfRangeException(parameter, value, "The limit must be between zero and its default.");

        return value;
    }
}
