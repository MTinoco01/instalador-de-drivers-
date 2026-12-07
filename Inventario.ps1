#requires -Version 7.6
param([switch]$Test)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework
$files='Assembly','Win32','Inventory','PropertyReader','Scanner' | ForEach-Object {Join-Path $PSScriptRoot "Core/$_.cs"}
Add-Type -Path $files -CompilerOptions '/nullable:enable'
$window=[Windows.Markup.XamlReader]::Parse((Get-Content "$PSScriptRoot\Inventario.xaml" -Raw))
foreach($name in 'Summary','RefreshButton','Filter','Search','Rows','Details','Status','Busy'){Set-Variable -Name $name -Value $window.FindName($name)}
$state=@{scan=$null;job=$null;ok=$false}
$Status.Text='Modo portátil   ·   Somente leitura   ·   Nenhum driver será alterado'
function Update-List {
 if(!$state.scan){return}
 $q=$Search.Text
 $Rows.ItemsSource=@($state.scan.Devices | Where-Object {
   ($Filter.SelectedIndex -eq 0 -or ($Filter.SelectedIndex -eq 3 -and $null -ne $_.ActiveProblem) -or
    ($Filter.SelectedIndex -eq 1 -and $_.Presence -eq 'Present') -or ($Filter.SelectedIndex -eq 2 -and $_.Presence -eq 'Absent') -or ($Filter.SelectedIndex -eq 4 -and $_.Presence -eq 'Unknown')) -and
    (!$q -or (($_.Name,$_.ClassName,$_.InfPath,$_.InstanceId,($_.HardwareIds -join ' '),($_.CompatibleIds -join ' ') -join ' ').Contains($q,[StringComparison]::OrdinalIgnoreCase)))
 } | Sort-Object @{Expression={$null -eq $_.ActiveProblem}},Name)
 if($Rows.Items.Count){$Rows.SelectedIndex=0}
}
$Rows.add_SelectionChanged({
 $d=$Rows.SelectedItem
 if(!$d){$Details.Clear();return}
 $Details.Text=@($d.Name,$d.Diagnosis,"Instância  $($d.InstanceId)","Fornecedor  $($d.Provider)    Versão  $($d.DriverVersion)    Data  $($d.DriverDate)","Hardware  $($d.HardwareIds -join ' | ')","Compatíveis  $($d.CompatibleIds -join ' | ')") -join [Environment]::NewLine
})
$Search.add_TextChanged({Update-List})
$Filter.add_SelectionChanged({Update-List})
$timer=[Windows.Threading.DispatcherTimer]::new()
$timer.Interval=[TimeSpan]::FromMilliseconds(180)
function Start-Scan {
 $RefreshButton.IsEnabled=$false
 $Summary.Text='Consultando dispositivos do Windows…'
 $Busy.Visibility='Visible';$Busy.IsIndeterminate=$true
 $state.job=[powershell]::Create()
 $null=$state.job.AddScript('[Core.Scanner]::Scan([Threading.CancellationToken]::None,$null)')
 $state.async=$state.job.BeginInvoke()
 $timer.Start()
}
$timer.add_Tick({
 if(!$state.async.IsCompleted){return}
 $timer.Stop()
 try{
  $result=$state.job.EndInvoke($state.async)
  if($state.job.HadErrors){throw $state.job.Streams.Error[0]}
  $state.scan=$result[0]
  $devices=$state.scan.Devices
  $Summary.Text="$($devices.Count) dispositivos    ·    $(@($devices | Where-Object Presence -eq Present).Count) presentes    ·    $(@($devices | Where-Object Presence -eq Absent).Count) ausentes    ·    $(@($devices | Where-Object {$null -ne $_.ActiveProblem}).Count) com problema"
  Update-List
  $state.ok=$Rows.Items.Count -gt 0 -and $Details.Text.Length -gt 0
  if($Test){Write-Host $Summary.Text; $Filter.SelectedIndex=3;Write-Host "Filtro de problemas:" $Rows.Items.Count}
 }catch{$Summary.Text=$_.Exception.Message;Write-Warning $Summary.Text}
 finally{$state.job.Dispose();$state.job=$null;$RefreshButton.IsEnabled=$true;$Busy.Visibility='Hidden';if($Test){$window.Close()}}
})
$RefreshButton.add_Click({Start-Scan})
$window.add_Loaded({Start-Scan})
$window.add_Closed({$timer.Stop();if($state.job){$state.job.Dispose()}})
if($Test){$window.ShowInTaskbar=$false;$window.Opacity=0}
$null=$window.ShowDialog()
if($Test -and !$state.ok){throw 'Falha no teste da janela.'}
