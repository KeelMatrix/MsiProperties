# Security policy

Report vulnerabilities privately to keelmatrix@gmail.com or through [GitHub private vulnerability reporting](https://github.com/KeelMatrix/MsiProperties/security/advisories/new). Include the affected version, a minimal reproducer you can share safely, and the observed impact. The latest published line receives best-effort support. Use the private reporting route for vulnerabilities.

Treat every MSI byte and extracted property value as untrusted. The reader checks the compound storage, MSI root class and Property metadata it needs. It applies resource limits and does not run the installer, load embedded cabinet contents for extraction, verify signatures or establish whether a file is safe to install. Validate or escape property values before passing them to other tools, logs or user interfaces.

The reader leaves caller streams open and unchanged. Cancellation is cooperative and cannot interrupt a caller stream blocked inside a synchronous method. Resource limits govern parsing work. See the [resource ceilings](README.md#read-results-and-limits) and [privacy policy](PRIVACY.md).
