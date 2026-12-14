[CmdletBinding()]
param(
    [version]$Version='1.0.0.0',
    [string]$Certificate,
    [uri]$BaseUri,
    [switch]$Preview
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Arquivos-Nativos.ps1')
$source=Join-Path $PSScriptRoot 'dist'
if($Preview){
    $base=Join-Path $PSScriptRoot 'artifacts\preview'
    $id=[IO.File]::ReadAllText((Join-Path $base 'atual.txt')).Trim()
    if($id -cnotmatch '^[a-f0-9]{32}$'){throw 'Prévia inválida.'}
    $source=Join-Path $base $id
}
if($Version.Revision -lt 0){throw 'Use quatro números na versão.'}
if($BaseUri -and (!$Certificate -or $BaseUri.Scheme -ne 'https' -or !$BaseUri.AbsoluteUri.EndsWith('/'))){throw 'Informe certificado e endereço HTTPS terminado em barra.'}
$publisher='CN=MTinoco01'
if($Certificate){
    if($Certificate -notmatch '^[a-fA-F0-9]{40}$'){throw 'Identificador do certificado inválido.'}
    $cert=Get-Item -LiteralPath "Cert:\CurrentUser\My\$Certificate"
    if(!$cert.HasPrivateKey){throw 'Chave de assinatura indisponível.'}
    $publisher=[Security.SecurityElement]::Escape($cert.Subject)
}
$arch=if([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq 'Arm64'){'arm64'}else{'x64'}
$sdk=Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin\10.0.26100.0\$arch"
$out=Join-Path $PSScriptRoot ('artifacts\pacotes\'+[guid]::NewGuid().ToString('N'))
$stage=Join-Path $out 'app'
[void][IO.Directory]::CreateDirectory($stage)
$expected=Get-Content -LiteralPath (Join-Path $source 'release.sha256')
Assert-Release $source $expected
foreach($name in Get-RuntimeNames){[IO.File]::Copy((Join-Path $source $name),(Join-Path $stage $name))}
Assert-Release $stage $expected
Add-Type -AssemblyName System.Drawing
foreach($size in 44,50,150){
    $image=[Drawing.Bitmap]::new($size,$size)
    $paint=[Drawing.Graphics]::FromImage($image)
    $paint.SmoothingMode='AntiAlias'
    $paint.ScaleTransform($size/100.0,$size/100.0)
    $paint.Clear([Drawing.Color]::FromArgb(16,16,21))
    $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(239,84,103),9)
    $paint.DrawArc($pen,14,14,72,72,135,270)
    $paint.DrawLine($pen,47,54,70,31)
    $paint.FillEllipse([Drawing.Brushes]::White,42,44,15,15)
    $image.Save((Join-Path $stage "Logo$size.png"),[Drawing.Imaging.ImageFormat]::Png)
    $paint.Dispose()
    $pen.Dispose()
    $image.Dispose()
}
@"
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10" xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities" IgnorableNamespaces="uap rescap">
  <Identity Name="MTinoco01.GameBooster" Publisher="$publisher" Version="$Version" ProcessorArchitecture="$arch"/>
  <Properties><DisplayName>Game Booster</DisplayName><PublisherDisplayName>MTinoco01</PublisherDisplayName><Logo>Logo50.png</Logo></Properties>
  <Dependencies><TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0"/></Dependencies>
  <Resources><Resource Language="pt-BR"/></Resources>
  <Applications><Application Id="GameBooster" Executable="Ui.exe" EntryPoint="Windows.FullTrustApplication">
    <uap:VisualElements DisplayName="Game Booster" Description="Jogos e diagnóstico do PC" BackgroundColor="#101015" Square150x150Logo="Logo150.png" Square44x44Logo="Logo44.png"/>
  </Application></Applications>
  <Capabilities><rescap:Capability Name="runFullTrust"/></Capabilities>
</Package>
"@ | Set-Content -LiteralPath (Join-Path $stage 'AppxManifest.xml') -Encoding utf8
$file="GameBooster-$Version-$arch.msix"
$package=Join-Path $out $file
& "$sdk\makeappx.exe" pack /d $stage /p $package /o
if($LASTEXITCODE){throw 'Erro ao validar o pacote.'}
if($Certificate){
    & "$sdk\signtool.exe" sign /sha1 $Certificate /fd SHA256 $package
    if($LASTEXITCODE){throw 'Erro de assinatura.'}
    & "$sdk\signtool.exe" verify /pa $package
    if($LASTEXITCODE){throw 'Assinatura rejeitada.'}
    if($BaseUri){
        $url=[Security.SecurityElement]::Escape($BaseUri.AbsoluteUri)
@"
<AppInstaller xmlns="http://schemas.microsoft.com/appx/appinstaller/2018" Uri="$(($url))GameBooster.appinstaller" Version="$Version">
  <MainPackage Name="MTinoco01.GameBooster" Publisher="$publisher" ProcessorArchitecture="$arch" Version="$Version" Uri="$url$file"/>
  <UpdateSettings><OnLaunch HoursBetweenUpdateChecks="24" ShowPrompt="true" UpdateBlocksActivation="false"/></UpdateSettings>
</AppInstaller>
"@ | Set-Content -LiteralPath (Join-Path $out 'GameBooster.appinstaller') -Encoding utf8
    }
}else{Write-Warning 'Pacote de validação sem assinatura. Não distribua.'}
Write-Output $package
