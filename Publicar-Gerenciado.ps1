function Install-ManagedFiles {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Destination,[Parameter(Mandatory)][string]$Backup)
    $ErrorActionPreference='Stop'
    $Source=(Resolve-Path -LiteralPath $Source).Path
    $Destination=[IO.Directory]::CreateDirectory($Destination).FullName
    if(Test-Path -LiteralPath $Backup){throw 'A pasta de recuperação já existe.'}
    $Backup=[IO.Directory]::CreateDirectory($Backup).FullName
    foreach($folder in $Source,$Destination,$Backup){
        if(([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "Pasta redirecionada · $folder"}
    }
    foreach($process in Get-Process -Name Ui,CatalogService -ErrorAction SilentlyContinue){
        if($process.Path -and [IO.Path]::GetDirectoryName($process.Path) -eq $Destination){
            throw "Feche $($process.ProcessName) antes de publicar. Os dados foram preservados."
        }
    }
    $files=@(Get-ChildItem -LiteralPath $Source -Force | Sort-Object Name)
    if(!$files.Count){throw 'Publicação vazia.'}
    foreach($file in $files){
        $target=Join-Path $Destination $file.Name
        if($file.PSIsContainer -or $file.Name -eq 'Dados' -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){
            throw "Item inesperado na publicação · $($file.Name)"
        }
        if((Test-Path -LiteralPath $target) -and ((Get-Item -LiteralPath $target -Force).Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint))){
            throw "Destino inválido · $target"
        }
    }
    $done=[Collections.Generic.Stack[string]]::new()
    try{
        foreach($file in $files){
            $target=Join-Path $Destination $file.Name
            $old=Join-Path $Backup $file.Name
            $hash=(Get-FileHash -LiteralPath $file.FullName).Hash
            if([IO.File]::Exists($target)){[IO.File]::Replace($file.FullName,$target,$old)}
            else{[IO.File]::Move($file.FullName,$target)}
            $done.Push($file.Name)
            if((Get-FileHash -LiteralPath $target).Hash -ne $hash){throw "Falha de integridade · $target"}
        }
    }catch{
        $failure=$_.Exception.Message
        $errors=@()
        while($done.Count){
            $name=$done.Pop()
            $target=Join-Path $Destination $name
            $old=Join-Path $Backup $name
            $new=Join-Path $Source $name
            try{
                if([IO.File]::Exists($old)){[IO.File]::Replace($old,$target,$new)}
                else{[IO.File]::Move($target,$new)}
            }catch{$errors+=$_.Exception.Message}
        }
        if($errors.Count){throw "Recuperação incompleta. Confira $Backup. $failure $errors"}
        throw "Publicação interrompida. Alterações revertidas. $failure"
    }
}
