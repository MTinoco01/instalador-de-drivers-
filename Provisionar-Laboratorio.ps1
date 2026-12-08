[CmdletBinding()]
param([switch]$CheckOnly,[string]$ExpectedManifest)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Arquivos-Nativos.ps1')
$source=Join-Path $PSScriptRoot 'dist'
$programs=[Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles)
$target=Join-Path $programs 'Atualizador'
$manifest=Join-Path $source 'release.sha256'
if(!(Test-Path -LiteralPath (Join-Path $source 'native-tested.flag') -PathType Leaf)){throw 'Execute Preparar-Nativo.cmd antes.'}
$bytes=[IO.File]::ReadAllBytes($manifest)
$sha=[Security.Cryptography.SHA256]::Create()
try{$digest=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')}finally{$sha.Dispose()}
if($ExpectedManifest -and $ExpectedManifest -ne $digest){throw 'A publicação mudou durante a autorização.'}
$expected=[Text.Encoding]::ASCII.GetString($bytes).TrimEnd() -split '\r?\n'
Assert-Release $source $expected
Write-Host "Publicação conferida · $($expected.Count) arquivos · SHA-256 do manifesto $digest"
if(Test-Path -LiteralPath $target){
    Assert-ProtectedInstall $target $expected $digest
    Write-Host 'A mesma versão já está instalada.'
    return
}
if($CheckOnly){Write-Host "Destino previsto · $target";return}
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
$admin=([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if(!$admin){
    if($ExpectedManifest){throw 'A elevação não foi concluída.'}
    Write-Host 'O Windows solicitará UAC para copiar o aplicativo. Nenhum driver será instalado.'
    $arguments='-NoLogo -NoProfile -File "'+$PSCommandPath+'" -ExpectedManifest '+$digest
    $proc=Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList $arguments -Verb RunAs -WorkingDirectory $programs -WindowStyle Normal -Wait -PassThru
    if($proc.ExitCode -ne 0){throw "O provisionamento não terminou. Código $($proc.ExitCode)."}
    Assert-ProtectedInstall $target $expected $digest
    return
}
$stage=Join-Path $programs ('Atualizador-preparo-'+[guid]::NewGuid().ToString('N'))
$acl=[Security.AccessControl.DirectorySecurity]::new()
$acl.SetAccessRuleProtection($true,$false)
$admins=[Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
$acl.SetOwner($admins)
foreach($rule in @(@('S-1-5-32-544','FullControl'),@('S-1-5-18','FullControl'),@('S-1-5-32-545','ReadAndExecute'))){
    $sid=[Security.Principal.SecurityIdentifier]::new($rule[0])
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,$rule[1],'ContainerInherit,ObjectInherit','None','Allow'))
}
[IO.FileSystemAclExtensions]::Create([IO.DirectoryInfo]::new($stage),$acl)
foreach($name in Get-RuntimeNames){
    [IO.File]::Copy((Join-Path $source $name),(Join-Path $stage $name),$false)
}
Assert-Release $stage $expected
[IO.File]::WriteAllText((Join-Path $stage 'installed.flag'),$digest)
foreach($file in Get-ChildItem -LiteralPath $stage -File -Force){
    $rights=[IO.FileSystemAclExtensions]::GetAccessControl($file)
    $rights.SetOwner($admins)
    [IO.FileSystemAclExtensions]::SetAccessControl($file,$rights)
    $actual=[IO.FileSystemAclExtensions]::GetAccessControl($file)
    if(!$admins.Equals($actual.GetOwner([Security.Principal.SecurityIdentifier]))){throw "Proprietário inesperado · $($file.Name)"}
}
if([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($stage)) -ne $programs -or
   [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($target)) -ne $programs){throw 'Destino inesperado.'}
Assert-ProtectedInstall $stage $expected $digest
[IO.Directory]::Move($stage,$target)
Write-Host "Cópia protegida preparada em $target"
