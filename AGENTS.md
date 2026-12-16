# Contributor instructions

The library lives under `src/KeelMatrix.MsiProperties`. Unit tests and installer comparison tools live under `tests`. Package and release checks live under `build`.

Use the SDK in `global.json`. Restore with `NuGet.config` and locked mode, then build and test Release. During iteration, use a focused test filter. Run the package and consumer checks before handing off a shipping change.

Update the public API baseline and user documentation when changing a public contract. Keep changes scoped to this repository.
