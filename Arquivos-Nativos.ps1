# Lista fechada. Dados, scripts, símbolos e arquivos extras nunca são provisionados.
function Get-RuntimeNames {
    foreach($app in 'Ui','InstallerWorker','Extractor','CatalogService'){
        foreach($suffix in '.exe','.dll','.deps.json','.runtimeconfig.json'){"$app$suffix"}
    }
    'Core.dll','NativeBridge.dll','e_sqlite3.dll','Microsoft.Data.Sqlite.dll',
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
