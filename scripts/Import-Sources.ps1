# Compilation commune : le lanceur et verify.ps1 passent par cette fonction.
function Import-Sources {
    param(
        [Parameter(Mandatory = $true)][string]$Root,
        [switch]$Tests
    )

    # Garde : Add-Type deux fois dans la même session échoue (« le type existe déjà »).
    $guard = 'AudioProtheses.Dsp.GainRamp'
    if (-not (Test-Path -LiteralPath (Join-Path $Root 'src\Dsp\GainRamp.cs'))) {
        $guard = 'AudioProtheses.Tests.TestRunner'
    }
    if ($guard -as [type]) { return }

    $files = @()
    $srcDir = Join-Path $Root 'src'
    if (Test-Path -LiteralPath $srcDir) {
        $files += @(Get-ChildItem -LiteralPath $srcDir -Recurse -Filter '*.cs' | Sort-Object FullName | ForEach-Object { $_.FullName })
    }
    if ($Tests) {
        $testsDir = Join-Path $Root 'tests'
        if (Test-Path -LiteralPath $testsDir) {
            $files += @(Get-ChildItem -LiteralPath $testsDir -Filter '*.cs' | Sort-Object FullName | ForEach-Object { $_.FullName })
        }
    }
    if ($files.Count -eq 0) { throw 'Import-Sources : aucun fichier .cs à compiler.' }

    $refs = @('System.Windows.Forms', 'System.Drawing', 'System.Core')
    # Les tests fabriquent et lisent des zip (UpdateTests) ; l'app n'en a pas besoin.
    if ($Tests) { $refs += @('System.IO.Compression', 'System.IO.Compression.FileSystem') }
    Add-Type -Path $files -ReferencedAssemblies $refs
}
