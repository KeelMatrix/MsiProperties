# MSI comparison fixtures

[installers.json](installers.json) pins eight installer downloads from original publishers. The test suite downloads them to a temporary cache and checks SHA-256 before opening them. No installer binaries are checked in or executed.

The full Property maps were compared with Windows Installer in read-only database mode and `msiinfo export <file> Property` from msitools 0.106. LAPS and 7-Zip were also compared with the BLINT 4.1.1 CFB and MSI readers. The package consumer compares the count and SHA-256 of all ordinal-sorted key/value pairs. Strings are serialized as length-prefixed UTF-8 using .NET's BinaryWriter format.

Use [Read-WindowsPropertyTable.ps1](Read-WindowsPropertyTable.ps1) on Windows or `msiinfo export <file> Property` wherever msitools is installed to reproduce the read-only comparisons. Synthetic controls in the test project exercise metadata structures and limits separately from publisher fixtures.

The LAPS fixture records the 31 physical cabinet sectors from its FAT chain. The isolated consumers reject any read intersecting those sectors.
