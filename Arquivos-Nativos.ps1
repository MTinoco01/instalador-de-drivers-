# Lista fechada. Dados, scripts, símbolos e arquivos extras nunca são provisionados.
function Get-RuntimeNames {
    foreach($app in 'Ui','InstallerWorker','Extractor','CatalogService'){
        foreach($suffix in '.exe','.dll','.deps.json','.runtimeconfig.json'){"$app$suffix"}
    }
    'FpsWorker.exe','Core.dll','NativeBridge.dll','e_sqlite3.dll','Microsoft.Data.Sqlite.dll',
    'SQLitePCLRaw.batteries_v2.dll','SQLitePCLRaw.core.dll','SQLitePCLRaw.provider.e_sqlite3.dll',
    'System.CodeDom.dll','System.Management.dll'
}
function Get-ReleaseHashes([string]$Folder) {
    if((Get-Item -LiteralPath $Folder).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Pasta redirecionada.'}
    foreach($name in Get-RuntimeNames){
        $path=Join-Path $Folder $name
        $entry=Get-Item -LiteralPath $path -Force -ErrorAction Stop
        if($entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Arquivo inválido · $name"}
        "$((Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash)  $name"
    }
}
function Assert-Release([string]$Folder,[string[]]$Expected){
    $actual=@(Get-ReleaseHashes $Folder)
    if(!$Expected -or ($actual -join [char]10) -cne ($Expected -join [char]10)){
        throw 'Arquivos divergentes da publicação testada. Execute Preparar-Nativo.cmd novamente.'
    }
}
function Assert-InstalledRelease([string]$Folder,[string[]]$Expected,[string]$Digest){
    Assert-Release $Folder $Expected
    $marker=Get-Item -LiteralPath (Join-Path $Folder 'installed.flag') -Force -ErrorAction Stop
    if($marker.PSIsContainer -or ($marker.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
       $Digest -notmatch '^[0-9a-f]{64}$' -or [IO.File]::ReadAllText($marker.FullName).Trim() -ne $Digest){
        throw 'Marcador de instalacao divergente.'
    }
    $allowed=@(Get-RuntimeNames)+@('installed.flag')
    foreach($entry in Get-ChildItem -LiteralPath $Folder -Force -ErrorAction Stop){
        if($entry.Name -notin $allowed){throw "Item inesperado na pasta protegida: $($entry.Name)"}
    }
}

function Assert-InstallDescriptor([Security.AccessControl.FileSystemSecurity]$Acl,[string]$Name) {
    $trusted='S-1-5-32-544','S-1-5-18'
    $sid=[Security.Principal.SecurityIdentifier]
    if($Acl.GetOwner($sid).Value -notin $trusted){throw "Proprietario inesperado em $Name"}
    $raw=[Security.AccessControl.RawSecurityDescriptor]::new($Acl.GetSecurityDescriptorBinaryForm(),0)
    if($null -eq $raw.DiscretionaryAcl){throw "Permissoes ausentes em $Name"}
    $read=[int]([Security.AccessControl.FileSystemRights]::ReadAndExecute -bor [Security.AccessControl.FileSystemRights]::Synchronize)
    foreach($ace in $raw.DiscretionaryAcl){
        if($ace.AceType -eq 'AccessDenied'){continue}
        if($ace.AceType -ne 'AccessAllowed'){throw "Permissao desconhecida em $Name"}
        if($ace.SecurityIdentifier.Value -notin $trusted -and ($ace.AccessMask -band (-bnot $read))){
            throw "Permissao excessiva em $Name"
        }
    }
}

function Assert-ProtectedInstall([string]$Folder,[string[]]$Expected,[string]$Digest){
    Assert-InstalledRelease $Folder $Expected $Digest
    $items=@(Get-Item -LiteralPath $Folder -Force -ErrorAction Stop)+@(Get-ChildItem -LiteralPath $Folder -Force -ErrorAction Stop)
    foreach($item in $items){
        Assert-InstallDescriptor (Get-Acl -LiteralPath $item.FullName -ErrorAction Stop) $item.Name
    }
    Write-Host 'Proprietarios e permissoes de escrita conferidos.'
}
