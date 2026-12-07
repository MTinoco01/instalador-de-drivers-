param(
    [ValidateSet('x64','ARM64')] [string]$Arch = $(if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq 'Arm64') {'ARM64'} else {'x64'}),
    [ValidateSet('Debug','Release')] [string]$Configuration = 'Release',
    [switch]$RequireNative, [switch]$ManagedOnly, [switch]$Offline, [switch]$Run
)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $env:Path="$env:ProgramFiles\dotnet;$env:Path"
    $extra=@()
    if($Offline){$extra=@("--source","$HOME\.nuget\packages")}
    $msbuild=(Get-Command MSBuild.exe -ErrorAction SilentlyContinue).Source
    if (!$msbuild) {
        $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path $vswhere) { $msbuild=& $vswhere -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1 }
    }
    if ($RequireNative -and ($ManagedOnly -or !$msbuild)) { throw "MSBuild C++ obrigatório. Execute Preparar-Nativo.cmd." }
    if ($ManagedOnly -or !$msbuild) {
        Write-Host "Compilando modo gerenciado, sem operações administrativas."
        $dest=Join-Path $PSScriptRoot "dist-managed"
        $rid="win-"+$Arch.ToLowerInvariant()
        foreach($project in "Ui","CatalogService","Tests"){
            $out=if($project -eq "Tests"){Join-Path $PSScriptRoot "artifacts\managed-tests"}else{$dest}
            & dotnet publish "$project\$project.csproj" -c $Configuration "-p:Platform=$Arch" -p:ManagedOnly=true -r $rid --self-contained false -o $out @extra
            if($LASTEXITCODE){throw "Falha ao publicar $project"}
        }
        Set-Content -LiteralPath (Join-Path $dest "portable.flag") -Value "Dados locais"
        if([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq $Arch){
            & "$out\Tests.exe" --managed --require-current-sqlite --catalog-dir $dest
            if($LASTEXITCODE){throw "Falha nos testes gerenciados"}
            if($Run){& "$dest\Ui.exe"}
        }
        return
    }
    if (!$msbuild) { throw 'Instale o MSBuild com ferramentas C++ e Windows SDK. Consulte README.md.' }
    if (!(Get-Command dotnet.exe -ErrorAction Ignore)) { throw 'Instale o SDK .NET 10.' }
    & $msbuild 'NativeBridge\NativeBridge.vcxproj' /m "/p:Platform=$Arch" "/p:Configuration=$Configuration"
    if ($LASTEXITCODE) { throw 'Falha no NativeBridge.' }
    foreach ($project in 'Ui','InstallerWorker','CatalogService','Extractor','Tests') {
        & dotnet build "$project\$project.csproj" -c $Configuration "-p:Platform=$Arch" @extra
        if ($LASTEXITCODE) { throw "Falha ao compilar $project." }
    }
    $rid='win-'+$Arch.ToLowerInvariant()
    $output="bin\$Arch\$Configuration\net10.0-windows\$rid"
    $dest=Join-Path $PSScriptRoot "dist"
    if (!(Test-Path $dest)) { New-Item -ItemType Directory -Path $dest | Out-Null }
    $marker=Join-Path $dest "native-tested.flag"
    if(Test-Path -LiteralPath $marker){Remove-Item -LiteralPath $marker}
    foreach ($project in "Extractor","CatalogService","InstallerWorker","Ui") {
        & dotnet publish "$project\$project.csproj" -c $Configuration "-p:Platform=$Arch" -r $rid --self-contained false -o $dest @extra
        if ($LASTEXITCODE) { throw "Falha ao publicar $project." }
    }
    if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq $Arch) {
        & ".\Tests\$output\Tests.exe" --require-current-sqlite --catalog-dir $dest
        if ($LASTEXITCODE) { throw 'Falha nos testes.' }
        foreach($file in "Ui.exe","InstallerWorker.exe","Extractor.exe","NativeBridge.dll","e_sqlite3.dll"){
            if(!(Test-Path -LiteralPath (Join-Path $dest $file))){throw "Arquivo ausente na distribuição: $file"}
        }
        if((Get-FileHash "$dest\NativeBridge.dll").Hash -ne (Get-FileHash "Tests\$output\NativeBridge.dll").Hash){throw "DLL publicada diverge da testada."}
        . (Join-Path $PSScriptRoot 'Arquivos-Nativos.ps1')
        Get-ReleaseHashes $dest | Set-Content -LiteralPath (Join-Path $dest 'release.sha256') -Encoding ascii
        Set-Content -LiteralPath $marker -Value "Testes locais de leitura concluídos"
        if ($Run) { & "$dest\Ui.exe" }
    } else { Write-Warning "Compilação cruzada. Execute Tests\$output\Tests.exe no Windows $Arch." }
    Write-Host "Interface em $dest\Ui.exe"
} finally { Pop-Location }





