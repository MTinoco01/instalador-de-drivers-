# PowerShell 7.6 ou superior. Compila os mesmos arquivos do scanner em memória.
$ErrorActionPreference = 'Stop'
$files = 'Assembly','Win32','Inventory','PropertyReader','Scanner' | ForEach-Object {
    Join-Path $PSScriptRoot "../Core/$_.cs"
}
if (-not ('Core.Scanner' -as [type])) { Add-Type -Path $files -CompilerOptions '/nullable:enable' }
$timer = [Diagnostics.Stopwatch]::StartNew()
$s = [Core.Scanner]::Scan([Threading.CancellationToken]::None,$null)
$timer.Stop()
"Host $($s.Host.Architecture) $($s.Host.Version) | $($timer.ElapsedMilliseconds) ms | erros $($s.ErrorCount)"
$s.Devices | Group-Object Presence,ActiveProblem | Format-Table Name,Count
function Compare-View($flag,$rows) {
    $parts = $flag.Split(" ")
    $lines = & "$env:SystemRoot\System32\pnputil.exe" /enum-devices @parts
    if ($LASTEXITCODE -ne 0) { throw "PnPUtil $flag falhou ($LASTEXITCODE)" }
    # Primeiro campo de cada bloco. Independe do idioma do título.
    $ids = @((($lines -join [char]10) -split '\n\s*\n') | ForEach-Object {
        if ($_ -match '^[^:\r\n]+:\s*([^\r\n]+\\[^\r\n]+)') { $Matches[1].Trim() }
    })
    $actual = @($rows | ForEach-Object InstanceId)
    $diff = @(Compare-Object -ReferenceObject $ids -DifferenceObject $actual)
    "$flag | PnPUtil $($ids.Count) | scanner $($actual.Count) | divergências $($diff.Count)"
    if ($diff.Count) { throw 'Verifique hotplug, codificação do console ou formato da saída do PnPUtil.' }
}
Compare-View '/connected' @($s.Devices | Where-Object InPresent)
Compare-View '/disconnected' @($s.Devices | Where-Object { $_.InAll -and !$_.InPresent })
Compare-View '/problem 28' @($s.Devices | Where-Object ActiveProblem -eq 28)

Compare-View '/problem 43' @($s.Devices | Where-Object ActiveProblem -eq 43)
if($s.ErrorCount -ne 0){throw 'Inventario incompleto. Confira os erros do scanner.'}
