# Privacy

KeelMatrix.MsiProperties reads bytes from a caller-provided stream and returns authored properties in memory. The library does not collect telemetry, use a network client, write temporary files or persist the properties. Results and diagnostic codes contain no exception messages. Diagnostic codes carry no filename or property content.

The calling application controls where the stream reads from and what happens to returned values and caller exceptions. A caller-provided stream may perform its own I/O. Handle MSI properties according to your application's data policy. Validate or escape raw property text for its destination before displaying, logging or forwarding it.
