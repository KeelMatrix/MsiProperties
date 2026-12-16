namespace KeelMatrix.MsiProperties;

/// <summary>A stable, content-free reason for a read outcome.</summary>
public enum MsiDiagnosticCode
{
    /// <summary>The complete Property table was read.</summary>
    None = 0,

    /// <summary>The Property table is absent.</summary>
    TableAbsent = 1,

    /// <summary>The container signature or root storage class does not identify an MSI package.</summary>
    NotMsiPackage = 2,

    /// <summary>The compound file uses an unsupported major version.</summary>
    ContainerVersion = 3,

    /// <summary>The string pool declares an unsupported code page.</summary>
    CodePage = 4,

    /// <summary>The Property columns do not describe the standard two-column schema.</summary>
    PropertySchema = 5,

    /// <summary>The compound file storage is damaged or inconsistent.</summary>
    ContainerData = 6,

    /// <summary>A required metadata stream is missing.</summary>
    MissingMetadata = 7,

    /// <summary>Table declarations are inconsistent or damaged.</summary>
    TableDeclarations = 8,

    /// <summary>Pool entries, declared lengths or encoded bytes are inconsistent or invalid.</summary>
    StringPool = 9,

    /// <summary>A metadata string reference points outside the populated pool.</summary>
    StringReference = 10,

    /// <summary>A Property key or value uses null reference zero.</summary>
    NullProperty = 11,

    /// <summary>Two Property rows have the same ordinal key.</summary>
    DuplicateProperty = 12,

    /// <summary>The Property stream does not contain whole rows.</summary>
    PropertyRows = 13,

    /// <summary>The container exceeds the selected length limit.</summary>
    ContainerLimit = 14,

    /// <summary>A metadata stream exceeds the selected length limit.</summary>
    MetadataLimit = 15,

    /// <summary>A pool string exceeds the selected encoded length limit.</summary>
    StringLimit = 16,

    /// <summary>The pool exceeds the selected entry limit.</summary>
    PoolEntryLimit = 17,

    /// <summary>The Property table exceeds the selected row limit.</summary>
    PropertyRowLimit = 18,

    /// <summary>A physical read would exceed the total requested byte budget.</summary>
    ReadByteLimit = 19,

    /// <summary>An operation would exceed the stream operation budget.</summary>
    StreamOperationLimit = 20,
}
