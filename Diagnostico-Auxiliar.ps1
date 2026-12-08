# Classificação exclusiva do diagnóstico de leitura. Nunca autoriza instalação.
function Get-ProbeState([string]$Text,[string]$Previous,[bool]$Started) {
    if(!$Started -and $Text -ceq $Previous){return 'Aguardando'}
    if($Text.StartsWith('Operação interrompida')){return 'Interrompido'}
    if(!$Text.StartsWith('Comunicação autenticada com o auxiliar elevado.')){return 'Aguardando'}
    if($Text -match '(?m)^Pendente\s'){return 'Pendencias'}
    foreach($item in 'Sistema','SQLite','SHA-256 da ponte nativa','Registro de inicialização','PnPUtil','Restauração do Sistema'){
        if($Text -notmatch ('(?m)^OK\s+·\s+'+[regex]::Escape($item)+'\s+·\s+\S')){return 'Incompleto'}
    }
    return 'Concluido'
}

function Save-ProbeReport([string]$Folder,[string]$State,[string]$Detail) {
    [void][IO.Directory]::CreateDirectory($Folder)
    $path=Join-Path $Folder ('auxiliar-'+[guid]::NewGuid().ToString('N')+'.txt')
    $lines=@('Diagnóstico local do auxiliar',[DateTimeOffset]::Now.ToString('o'),$State,'',$Detail,'','Este relatório não autoriza a instalação de drivers.')
    [IO.File]::WriteAllLines($path,[string[]]$lines,[Text.UTF8Encoding]::new($true))
    return $path
}
