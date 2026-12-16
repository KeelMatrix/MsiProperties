param([Parameter(Mandatory)][string] $MsiPath)

$ErrorActionPreference = 'Stop'
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = $view = $record = $null
try {
    # MSIDBOPEN_READONLY. This opens a database and fetches authored strings.
    $database = $installer.OpenDatabase($MsiPath, 0)
    $view = $database.OpenView('SELECT `Property`, `Value` FROM `Property`')
    [void] $view.Execute()
    $properties = [System.Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
    while ($null -ne ($record = $view.Fetch())) {
        try {
            $properties.Add($record.StringData(1), $record.StringData(2))
        } finally {
            [void][Runtime.InteropServices.Marshal]::ReleaseComObject($record)
            $record = $null
        }
    }
    $properties | ConvertTo-Json -Compress
} finally {
    if ($null -ne $record) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($record) }
    if ($null -ne $view) {
        [void] $view.Close()
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($view)
    }
    if ($null -ne $database) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($database) }
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
}
