#requires -Version 7.2
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
& (Join-Path $project 'Abrir-Previa.ps1') -CheckOnly
. (Join-Path $project 'Arquivos-Nativos.ps1')
$preview=Join-Path $project 'artifacts\preview'
$id=[IO.File]::ReadAllText((Join-Path $preview 'atual.txt')).Trim()
if($id -cnotmatch '^[a-f0-9]{32}$'){throw 'Identificador invalido.'}
$source=Join-Path $preview $id
$folder=[IO.Directory]::CreateTempSubdirectory('Atualizador-WPF-').FullName
$app=$null
try{
    foreach($name in Get-RuntimeNames){
        [IO.File]::Copy((Join-Path $source $name),(Join-Path $folder $name))
    }
    Assert-Release $folder ([IO.File]::ReadAllLines((Join-Path $source 'release.sha256')))
    Set-Content (Join-Path $folder 'portable.flag') 'teste local'
    Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
    $a=[Windows.Automation.AutomationElement]
    $scope=[Windows.Automation.TreeScope]::Descendants
    function Find($property,$value){
        $window.FindFirst($scope,[Windows.Automation.PropertyCondition]::new($property,$value))
    }
    $app=Start-Process (Join-Path $folder 'Ui.exe') -WorkingDirectory $folder -WindowStyle Normal -PassThru
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do{
        Start-Sleep -Milliseconds 250
        $app.Refresh()
        if($app.HasExited){throw "Interface encerrou com codigo $($app.ExitCode)"}
        if($timer.Elapsed.TotalSeconds -gt 45){throw 'Botao SCAN ausente na abertura.'}
        if($app.MainWindowHandle -eq [IntPtr]::Zero){continue}
        # O indicador de entrada do Windows pode ocupar MainWindowHandle.
        $window=$a::RootElement.FindFirst([Windows.Automation.TreeScope]::Children,
            [Windows.Automation.AndCondition]::new(
                [Windows.Automation.PropertyCondition]::new($a::ProcessIdProperty,$app.Id),
                [Windows.Automation.PropertyCondition]::new($a::ClassNameProperty,'Window')))
        if(!$window){continue}
        $scan=Find $a::AutomationIdProperty 'ScanButton'
    }until($scan)
    $online=Find $a::AutomationIdProperty 'Online'
    if($online.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne 'Off'){throw 'Consulta online ativada por padrao.'}
    $web=Find $a::AutomationIdProperty 'WebCatalog'
    if($web.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -ne 'Off'){throw 'Envio de IDs ativado por padrao.'}
    $scan.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $timer.Restart()
    do{
        Start-Sleep -Milliseconds 300
        if($timer.Elapsed.TotalSeconds -gt 220){throw 'O scan nao mostrou resultados no prazo.'}
        $title=Find $a::AutomationIdProperty 'ResultTitle'
    }until($title -and !$title.Current.IsOffscreen)
    Write-Host $title.Current.Name
    foreach($key in 'DeviceCount','OfferCount','ProblemCount'){
        $count=(Find $a::AutomationIdProperty $key).Current.Name
        if($count -notmatch '^[0-9]+$'){throw "Contador invalido $key"}
        Write-Host "$key $count"
    }
    $lookup=(Find $a::AutomationIdProperty 'FindingSearch').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $lookup.SetValue([guid]::NewGuid().ToString('N'))
    Start-Sleep -Milliseconds 300
    $labels=$window.FindAll($scope,[Windows.Automation.PropertyCondition]::new($a::ControlTypeProperty,[Windows.Automation.ControlType]::Text))
    if(!($labels|Where-Object {$_.Current.Name -like 'Nenhum resultado corresponde*' -or $_.Current.Name -like 'Nenhum item para exibir*'})){throw 'Busca no resumo nao indicou lista vazia.'}
    $lookup.SetValue('')
    Write-Host 'Busca no resumo OK.'
    (Find $a::NameProperty 'Novo scan').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
    if(!(Find $a::AutomationIdProperty 'ScanButton').Current.IsEnabled){throw 'Novo scan indisponivel.'}
    (Find $a::NameProperty 'Dispositivos').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $status=(Find $a::AutomationIdProperty 'Status').Current.Name
    if($status -notlike 'Leitura local conclu*'){throw "Inventario incompleto. $status"}
    Write-Host $status
    if($window.Current.Name -notlike '*Modo nativo*Projeto*'){throw 'Modo inesperado.'}
    $advice=(Find $a::AutomationIdProperty 'Advice')
    if(!$advice.Current.Name){throw 'Sem orientacao para o dispositivo selecionado.'}
    $search=(Find $a::AutomationIdProperty 'Search').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $search.SetValue([guid]::NewGuid().ToString('N'))
    if($advice.Current.Name){throw 'Orientacao desatualizada para lista vazia.'}
    $search.SetValue('')
    if(!$advice.Current.Name){throw 'Orientacao ausente apos limpar o filtro.'}
    # Metadados simulados apenas na copia temporaria. Nao baixar o pacote.
    $json=(Find $a::AutomationIdProperty 'Details').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
    $device=($json|ConvertFrom-Json -Depth 64).Atual
    if($device.Presence -eq 'Present' -and $device.HardwareIds.Count -gt 0){
        $hardware=$device.HardwareIds[0]
        $bytes=[Text.Encoding]::UTF8.GetBytes($hardware.ToUpperInvariant())
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
        $cache=Join-Path $folder 'Dados\ConsultasMicrosoft'
        [void][IO.Directory]::CreateDirectory($cache)
        $page=@{Hardware=$hardware;CheckedUtc=[DateTimeOffset]::UtcNow.ToString('o');Error=$null;Packages=@(@{Id=[guid]::NewGuid().ToString();Title='Pacote simulado de teste'})}
        $page|ConvertTo-Json -Depth 5|Set-Content (Join-Path $cache "$hash.json") -Encoding utf8
        (Find $a::AutomationIdProperty 'Home').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        (Find $a::AutomationIdProperty 'ScanButton').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        $timer.Restart()
        do{
            Start-Sleep -Milliseconds 300
            $packages=Find $a::NameProperty 'Ver pacotes'
            if($timer.Elapsed.TotalSeconds -gt 60){throw 'O scan nao associou o pacote simulado ao dispositivo.'}
        }until($packages)
        if($packages){
            $headings=$window.FindAll($scope,[Windows.Automation.PropertyCondition]::new($a::ControlTypeProperty,[Windows.Automation.ControlType]::Text))
            if(!($headings|Where-Object {$_.Current.Name -like 'Ofertas que precisam*'})){throw 'Pacote sem INF fora da revisao.'}
        }
        Write-Host 'WPF OK. Consulta simulada recuperada por hardware e encaminhada para revisao.'
    }else{Write-Host 'Sem ID na primeira linha. Associacao simulada coberta pela suite Core.'}
    (Find $a::NameProperty 'Backups').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $probe=Find $a::NameProperty ('Testar auxiliar '+[char]0xb7+' UAC')
    if(!$probe -or $probe.Current.IsEnabled){throw 'Botao administrativo ausente ou liberado fora da instalacao.'}
    Write-Host 'WPF OK. Inventario, filtro, orientacao e bloqueio administrativo confirmados.'
}finally{
    if($app -and !$app.HasExited){
        if($window){$window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()}else{[void]$app.CloseMainWindow()}
        if(!$app.WaitForExit(10000)){throw "Janela de teste ainda aberta. Pasta preservada em $folder"}
    }
    $resolved=[IO.Path]::GetFullPath($folder)
    $temp=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
    if([IO.Path]::GetDirectoryName($resolved) -eq $temp -and [IO.Path]::GetFileName($resolved).StartsWith('Atualizador-WPF-')){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
