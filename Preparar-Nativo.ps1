[CmdletBinding()]
param([switch]$CheckOnly,[string]$Installer,[switch]$Offline)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:Path="$env:ProgramFiles\dotnet;$env:Path"
$arch=if($env:PROCESSOR_ARCHITECTURE -eq 'ARM64'){'ARM64'}else{'x64'}
$vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$components=@('Microsoft.VisualStudio.Workload.VCTools','Microsoft.VisualStudio.Component.VC.Tools.x86.x64','Microsoft.VisualStudio.Component.Windows11SDK.26100')
if($arch -eq 'ARM64'){$components+='Microsoft.VisualStudio.Component.VC.Tools.ARM64'}
function Find-Tools {
    if(!(Test-Path -LiteralPath $vswhere)){return}
    $paths=& $vswhere -products '*' -requires $components[1] -property installationPath
    foreach($path in $paths){
        $ms=Join-Path $path 'MSBuild\Current\Bin\MSBuild.exe'
        $cl=Get-ChildItem "$path\VC\Tools\MSVC\*\bin\Host*\$arch\cl.exe" -ErrorAction Ignore
        $sdk=(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction Ignore).KitsRoot10
        if(!$sdk -or !$cl -or !(Test-Path $ms)){continue}
        foreach($v in Get-ChildItem "$sdk\Include" -Directory -ErrorAction Ignore){
            if((Test-Path "$($v.FullName)\um\newdev.h") -and (Test-Path "$sdk\Lib\$($v.Name)\um\$arch\newdev.lib")){
                return $ms
            }
        }
    }
}
if(!(Get-Command dotnet.exe -ErrorAction Ignore) -or !(& dotnet --list-sdks | Where-Object {$_ -match '^10\.'})){throw 'Instale o SDK .NET 10.'}
$ms=Find-Tools
Write-Host "Plataforma $arch. SDK .NET encontrado."
if([Environment]::OSVersion.Version.Build -lt 22000){Write-Warning "Windows 10 detectado. A compilação pode ser testada, mas o executor de drivers exige Windows 11."}
if(!$ms){
    Write-Host 'Faltam ferramentas MSVC ou Windows SDK.'
    if($CheckOnly){exit 2}
    if(!$Installer){
        $Installer=Join-Path $PSScriptRoot 'vs_BuildTools.exe'
        if(!(Test-Path -LiteralPath $Installer)){
            if($Offline){throw 'O instalador não está disponível localmente.'}
            $dir=Join-Path $env:TEMP ('Atualizador-BuildTools-'+[guid]::NewGuid().ToString('N'))
            New-Item -ItemType Directory -Path $dir | Out-Null
            $Installer=Join-Path $dir 'vs_BuildTools.exe'
            Write-Host 'Baixando o instalador oficial do Visual Studio Build Tools 2022...'
            try { Invoke-WebRequest -UseBasicParsing -Uri 'https://aka.ms/vs/17/release/vs_BuildTools.exe' -OutFile $Installer -TimeoutSec 120 }
            catch { throw "Download indisponível. Baixe https://aka.ms/vs/17/release/vs_BuildTools.exe, salve como vs_BuildTools.exe ao lado de Preparar-Nativo.cmd e execute novamente. $($_.Exception.Message)" }
        }
    }
    $Installer=(Resolve-Path -LiteralPath $Installer).Path
    $signature=Get-AuthenticodeSignature -LiteralPath $Installer
    if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -ne 'Microsoft Corporation'){
        throw 'O instalador não tem uma assinatura válida da Microsoft Corporation.'
    }
    $options=@('--wait','--norestart','--passive')
    if(Test-Path $vswhere){
        $existing=& $vswhere -latest -products Microsoft.VisualStudio.Product.BuildTools -version '[17.0,18.0)' -property installationPath
        if($existing){$options=@('modify','--installPath',('"'+$existing+'"'))+$options}
    }
    foreach($component in $components){$options+=@('--add',$component)}
    Write-Host 'O UAC será usado apenas para instalar as ferramentas de desenvolvimento da Microsoft.'
    $setup=Start-Process -FilePath $Installer -ArgumentList $options -Verb RunAs -WindowStyle Normal -Wait -PassThru
    if($setup.ExitCode -eq 3010){throw 'O instalador solicitou reinicialização. Reinicie quando conveniente e abra Preparar-Nativo.cmd novamente.'}
    if($setup.ExitCode -ne 0){throw "O instalador retornou $($setup.ExitCode). Consulte os logs dd_setup em TEMP."}
    $ms=Find-Tools
}
if(!$ms){throw 'MSVC e Windows SDK não foram encontrados após a instalação.'}
Write-Host "MSBuild encontrado em $ms"
if($CheckOnly){return}
$env:Path=(Split-Path -Parent $ms)+';'+$env:Path
& "$PSScriptRoot\build.ps1" -Arch $arch -RequireNative -Offline:$Offline
if(!(Test-Path "$PSScriptRoot\dist\native-tested.flag")){throw 'A validação nativa não terminou.'}
Write-Host 'Compilação e testes de leitura concluídos. Use Abrir.cmd. Nenhum driver foi instalado.'

