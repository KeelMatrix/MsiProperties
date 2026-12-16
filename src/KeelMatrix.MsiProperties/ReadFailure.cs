namespace KeelMatrix.MsiProperties;

// Used to unwind metadata parsing before any map is published.
internal sealed class ReadFailure(MsiReadStatus status, MsiDiagnosticCode diagnostic) : Exception
{
    internal MsiReadStatus Status { get; } = status;
    internal MsiDiagnosticCode Diagnostic { get; } = diagnostic;

    internal static ReadFailure Malformed(MsiDiagnosticCode diagnostic) => new(MsiReadStatus.Malformed, diagnostic);
    internal static ReadFailure Limit(MsiDiagnosticCode diagnostic) => new(MsiReadStatus.LimitExceeded, diagnostic);
    internal static ReadFailure Unsupported(MsiDiagnosticCode diagnostic) => new(MsiReadStatus.Unsupported, diagnostic);
}
