# Lanceur d'AudioProtheses : compile src\*.cs puis ouvre l'application.
# En production : conhost.exe powershell.exe -NoProfile -WindowStyle Hidden -File AudioProtheses.ps1 -Minimized
param(
    [switch]$Minimized
)

# La console est cachée : toute erreur doit passer par une boîte de dialogue et par erreur.log.
Add-Type -AssemblyName System.Windows.Forms

function Write-ErrorLog([string]$text) {
    try {
        $dir = Join-Path $env:APPDATA 'AudioProtheses'
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $line = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture) + ' ' + $text + [Environment]::NewLine
        [IO.File]::AppendAllText((Join-Path $dir 'erreur.log'), $line, (New-Object Text.UTF8Encoding $false))
    } catch { }
}

try {
    # Import-Sources contient la garde contre une double compilation dans la même session.
    . (Join-Path $PSScriptRoot 'scripts\Import-Sources.ps1')
    Import-Sources -Root $PSScriptRoot
    [void][AudioProtheses.Ui.App]::Run($PSScriptRoot, $Minimized.IsPresent)
} catch {
    $detail = ($_ | Out-String)
    if ($_.Exception.InnerException) { $detail += [Environment]::NewLine + $_.Exception.InnerException.ToString() }
    Write-ErrorLog $detail
    [void][System.Windows.Forms.MessageBox]::Show(
        "AudioProtheses n'a pas pu démarrer :`n`n" + $_.Exception.Message + "`n`nLe détail est dans le fichier erreur.log (dossier %APPDATA%\AudioProtheses).",
        'AudioProtheses', 'OK', 'Error')
    exit 1
}
