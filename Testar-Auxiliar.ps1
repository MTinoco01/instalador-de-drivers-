[CmdletBinding()]
param([switch]$SomenteAbrir)
$ErrorActionPreference='Stop'
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
if(([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){
    throw 'Abra Testar-Auxiliar.cmd como usuario comum.'
}
$dir=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Atualizador'
$exe=Join-Path $dir 'Ui.exe'
if(!(Test-Path -LiteralPath (Join-Path $dir 'installed.flag') -PathType Leaf)){
    throw 'Execute Configurar-Auxiliar.cmd primeiro.'
}
& (Join-Path $PSScriptRoot 'Provisionar-Laboratorio.ps1') -CheckOnly
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$session=(Get-Process -Id $PID).SessionId
$app=Get-Process -Name Ui -ErrorAction SilentlyContinue |
    Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe -and $_.MainWindowHandle -ne [IntPtr]::Zero } |
    Sort-Object StartTime -Descending | Select-Object -First 1
if(!$app){$app=Start-Process -FilePath $exe -WorkingDirectory $dir -WindowStyle Normal -PassThru}
function Find-Control($window,$type,$name){
    $filter=[Windows.Automation.AndCondition]::new(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$type),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$name))
    $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$filter)
}
$clock=[Diagnostics.Stopwatch]::StartNew()
$tab=$null
do{
    $app.Refresh()
    if($app.HasExited){throw 'O aplicativo foi encerrado durante a abertura.'}
    if($app.MainWindowHandle -ne [IntPtr]::Zero){
        $window=[Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
        $tab=Find-Control $window ([Windows.Automation.ControlType]::TabItem) 'Backups'
    }
    if(!$tab){Start-Sleep -Milliseconds 250}
}while(!$tab -and $clock.Elapsed.TotalSeconds -lt 30)
if(!$tab){throw 'Feche eventuais avisos do aplicativo e tente novamente.'}
$window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState([Windows.Automation.WindowVisualState]::Maximized)
[void](New-Object -ComObject WScript.Shell).AppActivate($app.Id)
$tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
$name='Testar auxiliar '+[char]0xb7+' UAC'
$button=Find-Control $window ([Windows.Automation.ControlType]::Button) $name
if(!$button -or $button.Current.ProcessId -ne $app.Id){throw 'Botao de diagnostico indisponivel nesta versao.'}
if(!$button.Current.IsEnabled){throw "Teste indisponivel. Confira os requisitos na aba Backups. $($button.Current.HelpText)"}
$invoke=$button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
$button.SetFocus()
. (Join-Path $PSScriptRoot 'Diagnostico-Auxiliar.ps1')
$edits=$window.FindAll([Windows.Automation.TreeScope]::Descendants,
    [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit))
$readers=@(foreach($edit in $edits){
    $value=$null
    if($edit.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern,[ref]$value) -and $value.Current.IsReadOnly){$value}
})
if($readers.Count -ne 1){throw 'Nao foi possivel identificar o rodape. Use o botao na aba Backups.'}
$output=$readers[0]
$previous=$output.Current.Value
if($SomenteAbrir){Write-Host 'Botao e painel de resultado localizados. Nenhuma elevacao solicitada.';return}
Write-Host 'Confirme o pedido do Windows. Aguarde o resultado sem iniciar outra tarefa no aplicativo.'
$started=$false
$clock.Restart()
try{
    $invoke.Invoke()
    do{
        Start-Sleep -Milliseconds 200
        $detail=$output.Current.Value
        if($detail.StartsWith('Em andamento') -and $detail.EndsWith($name)){$started=$true}
        $state=Get-ProbeState $detail $previous $started
        if($state -ne 'Aguardando'){break}
        if($clock.Elapsed.TotalSeconds -ge 150){
            $state='SemConfirmacao'
            $detail='Sem resultado novo confirmado em 150 segundos. Confira o rodape antes de repetir.'
            break
        }
    }while($true)
}catch{
    $state='SemConfirmacao'
    $detail=$_.Exception.Message
}
Write-Host $state
Write-Host $detail
$path=Save-ProbeReport (Join-Path $PSScriptRoot 'artifacts\diagnosticos') $state $detail
Write-Host "Relatorio salvo em $path"
if($state -ne 'Concluido'){exit 1}
