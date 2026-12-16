using System.Collections.ObjectModel;

namespace KeelMatrix.MsiProperties;

/// <summary>The immutable result of inspecting one MSI container.</summary>
public sealed class MsiReadResult
{
    private static readonly IReadOnlyDictionary<string, string> EmptyProperties =
        new ReadOnlyDictionary<string, string>(new SortedDictionary<string, string>(StringComparer.Ordinal));

    /// <summary>Gets the read outcome.</summary>
    public MsiReadStatus Status { get; }

    /// <summary>Gets the stable, content-free reason for the outcome.</summary>
    public MsiDiagnosticCode DiagnosticCode { get; }

    /// <summary>Gets the declared code page when a structurally readable pool header was encountered.</summary>
    public int? CodePage { get; }

    /// <summary>Gets the declared string reference width in bytes (2 or 3), when known.</summary>
    public int? StringReferenceWidth { get; }

    /// <summary>Gets the complete authored map in ordinal key order on success, or an empty map on failure.</summary>
    public IReadOnlyDictionary<string, string> Properties { get; }

    internal MsiReadResult(
        MsiReadStatus status, MsiDiagnosticCode diagnostic, int? codePage, int? referenceWidth,
        SortedDictionary<string, string>? properties = null)
    {
        Status = status;
        DiagnosticCode = diagnostic;
        CodePage = codePage;
        StringReferenceWidth = referenceWidth;
        Properties = properties is null ? EmptyProperties : new ReadOnlyDictionary<string, string>(properties);
    }
}
