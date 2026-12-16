namespace KeelMatrix.MsiProperties;

/// <summary>The outcome of reading the authored Property table.</summary>
public enum MsiReadStatus
{
    /// <summary>The complete Property table was read. It can be empty.</summary>
    Success = 0,

    /// <summary>The package has no Property table declaration, schema or data.</summary>
    MissingPropertyTable = 1,

    /// <summary>The format, code page or Property schema is outside the supported scope.</summary>
    Unsupported = 2,

    /// <summary>Container or MSI metadata needed for extraction is inconsistent or damaged.</summary>
    Malformed = 3,

    /// <summary>Reading would exceed one of the selected limits.</summary>
    LimitExceeded = 4,
}
