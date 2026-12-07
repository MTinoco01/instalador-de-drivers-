[CmdletBinding()]
param([string]$FonteLocal)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:Path="$env:ProgramFiles\dotnet;$env:Path"
if(!(Get-Command dotnet.exe -ErrorAction Ignore)){throw 'Instale o SDK .NET 10.'}
$source='https://api.nuget.org/v3/index.json'
if($FonteLocal){
    $source=(Resolve-Path -LiteralPath $FonteLocal).Path
    if(!(Test-Path -LiteralPath $source -PathType Container)){throw 'Indique uma pasta de pacotes NuGet.'}
}
$arch=if($env:PROCESSOR_ARCHITECTURE -eq 'ARM64'){'ARM64'}else{'x64'}
$rid='win-'+$arch.ToLowerInvariant()
$dest=Join-Path $PSScriptRoot 'dist-managed'
$stage=Join-Path $PSScriptRoot ('artifacts\sqlite-'+[guid]::NewGuid().ToString('N'))
$app=Join-Path $stage 'app'
$tests=Join-Path $stage 'tests'
foreach($project in 'Ui','CatalogService','Tests','InstallerWorker'){
    $target=if($project -eq 'Tests'){$tests}elseif($project -eq 'InstallerWorker'){Join-Path $stage 'worker'}else{$app}
    $projectFile=Join-Path $PSScriptRoot "$project\$project.csproj"
    & dotnet publish $projectFile -c Release "-p:Platform=$arch" -p:ManagedOnly=true -r $rid --self-contained false --source $source -o $target
    if($LASTEXITCODE){throw "Falha ao obter dependências ou compilar $project. A publicação anterior foi preservada."}
}
& (Join-Path $tests 'Tests.exe') --managed --require-current-sqlite --catalog-dir $app
if($LASTEXITCODE){throw 'Testes não aprovados. Publicação anterior preservada.'}
$libs=@('e_sqlite3.dll','Microsoft.Data.Sqlite.dll','SQLitePCLRaw.core.dll')+@(Get-ChildItem -LiteralPath $tests -Filter '*sqlite*.dll' -File | ForEach-Object Name)
foreach($file in ($libs | Sort-Object -Unique)){
    $expected=(Get-FileHash -LiteralPath (Join-Path $tests $file)).Hash
    foreach($folder in $app,(Join-Path $stage 'worker')){
        if((Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash -ne $expected){throw "Biblioteca divergente em $folder · $file"}
    }
}
foreach($file in 'Ui.exe','CatalogService.exe'){
    if(!(Test-Path -LiteralPath (Join-Path $app $file) -PathType Leaf)){throw "Executável ausente · $file"}
}
Set-Content -LiteralPath (Join-Path $app 'portable.flag') -Value 'Dados locais'
. (Join-Path $PSScriptRoot 'Publicar-Gerenciado.ps1')
Install-ManagedFiles -Source $app -Destination $dest -Backup (Join-Path $stage 'anterior')
try {
    Install-ManagedFiles -Source $tests -Destination (Join-Path $PSScriptRoot 'artifacts\managed-tests') -Backup (Join-Path $stage 'testes-anteriores')
} catch {
    throw "Aplicativo atualizado, mas a cópia local dos testes não foi atualizada. $($_.Exception.Message)"
}
Write-Host "Atualização validada. Arquivos anteriores em $stage\anterior."
