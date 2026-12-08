$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '..\Diagnostico-Auxiliar.ps1')
$header='Comunicação autenticada com o auxiliar elevado.'
$items='Sistema','SQLite','SHA-256 da ponte nativa','Registro de inicialização','PnPUtil','Restauração do Sistema'
$ok=(@($header)+@($items|ForEach-Object {"OK · $_ · verificado"})) -join [Environment]::NewLine
$cases=@(
    @($ok,'',$false,'Concluido'),
    @($ok,$ok,$false,'Aguardando'),
    @($ok,$ok,$true,'Concluido'),
    @($header,'',$true,'Incompleto'),
    @($ok.Replace('OK · SQLite','Pendente · SQLite'),'',$true,'Pendencias'),
    @('Operação interrompida · cancelada','',$false,'Interrompido'),
    @('Em andamento','',$true,'Aguardando'),
    @('Outra tarefa','',$true,'Aguardando')
)
foreach($case in $cases){
    $actual=Get-ProbeState $case[0] $case[1] $case[2]
    if($actual -ne $case[3]){throw "Esperado $($case[3]), recebido $actual"}
}
$path=Save-ProbeReport $env:TEMP 'Simulado' $ok
try{
    $text=[IO.File]::ReadAllText($path)
    if(!$text.Contains($ok) -or !$text.Contains('Simulado')){throw 'Relatório incompleto'}
}finally{Remove-Item -LiteralPath $path}
Write-Host 'Oito cenários simulados e gravação do relatório OK.'
