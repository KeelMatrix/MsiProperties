# Security Policy

## Supported versions

The latest published release line receives best-effort security support.

## Reporting a vulnerability

Email [keelmatrix@gmail.com](mailto:keelmatrix@gmail.com) privately. Keep vulnerability details out of public issues. Include the affected version, observed impact and a minimal example you can share safely.

## Handling MSI data

Treat every MSI byte and extracted property value as untrusted. The reader checks the compound storage, root object type, MSI root class and Property metadata it needs. It applies resource limits and does not run the installer, load embedded cabinet contents for extraction, verify signatures or establish whether a file is safe to install. Validate or escape property values before passing them to other tools, logs or user interfaces.

The reader leaves caller streams open and unchanged. Cancellation is cooperative and cannot interrupt a caller stream blocked inside a synchronous method. Resource limits govern parsing work. See the [resource ceilings](README.md#read-results-and-limits) and [privacy policy](PRIVACY.md).
