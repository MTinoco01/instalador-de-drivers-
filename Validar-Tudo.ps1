#requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Execute como usuario comum.'}
$arch=[Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
if($arch -notin 'x64','arm64'){throw 'Arquitetura sem suporte.'}
$platform=if($arch -eq 'arm64'){'ARM64'}else{'x64'}
$run=Join-Path $PSScriptRoot ('artifacts\validacao\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void][IO.Directory]::CreateDirectory($run)
$results=[Collections.Generic.List[object]]::new()
$pwsh=Join-Path $PSHOME 'pwsh.exe'
function Stage([string]$Name,[string]$Exe,[string[]]$Arguments,[string]$Skip){
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $log=Join-Path $run "$Name.txt"
    Write-Host "Executando $Name"
    if($Skip){$status='Pendente';Set-Content $log $Skip}
    else{
        try{
            & $Exe @Arguments *> $log
            if($LASTEXITCODE -ne 0){throw "Saida $LASTEXITCODE"}
            $status='OK'
        }catch{
            $status='Falha'
            Add-Content $log $_.Exception.Message
            Get-Content $log -Tail 6|Out-Host
        }
    }
    $results.Add([pscustomobject]@{Etapa=$Name;Estado=$status;Segundos=[math]::Round($timer.Elapsed.TotalSeconds,2);Log="$Name.txt"})
    ConvertTo-Json -InputObject $results.ToArray() | Set-Content (Join-Path $run 'resultado.json')
    Write-Host "$Name - $status"
}
Push-Location $PSScriptRoot
try{
    Write-Host "Relatorios em $run"
    $base=@('-NoProfile','-NonInteractive','-File')
    Stage 'compilacao' $pwsh ($base+@('build.ps1','-BuildOnly','-Offline','-Arch',$platform))
    $blocked=if($results[0].Estado -ne 'OK'){'Compilacao falhou. Binarios antigos ignorados.'}
    $bin="bin\$platform\Release\net10.0-windows\win-$arch"
    Stage 'integracao' ".\Tests\$bin\Tests.exe" @('--require-current-sqlite','--catalog-dir',"$PSScriptRoot\CatalogService\$bin",'--copy-test') $blocked
    foreach($test in 'Compare-Pnp','Provisionamento','Publicacao','Diagnostico-Auxiliar'){
        Stage $test $pwsh ($base+"Tests\$test.ps1")
    }
    $missing=if(!(Get-Command node.exe -ErrorAction Ignore)){'Instale Node com node:sqlite para este teste opcional.'}
    Stage 'schemas' 'node.exe' @('Tests/schema.mjs') $missing
    $installed=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Atualizador'
    $missing=if(!(Test-Path -LiteralPath $installed)){'Copia protegida ainda nao instalada.'}
    Stage 'instalacao' $pwsh ($base+@('Provisionar-Laboratorio.ps1','-CheckOnly')) $missing
    if(Test-Path -LiteralPath 'artifacts\preview\atual.txt'){
        Stage 'interface-previa' $pwsh ($base+'Tests\Interface-Previa.ps1')
    }
    $summary=@(
        '# Resultado da validação local'
        ''
        "Windows $([Environment]::OSVersion.Version) · $arch · $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss K')"
        ''
        '| Etapa | Resultado | Segundos |'
        '|---|---|---:|'
        foreach($row in $results){"| [$($row.Etapa)]($($row.Log)) | $($row.Estado) | $($row.Segundos) |"}
        ''
        'A integração usa o código compilado nesta rodada. A conferência da instalação usa a publicação de referência da pasta dist.'
        if($results.Etapa -contains 'interface-previa'){
            "O teste da interface usa a prévia $([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'artifacts\preview\atual.txt')).Trim())."
        }else{'Sem prévia publicada, a interface ficou fora da rodada.'}
        ''
        '## Comparação com o PnPUtil'
        ''
        Get-Content (Join-Path $run 'Compare-Pnp.txt') | Where-Object {$_ -match '^/(connected|disconnected|problem)'} | ForEach-Object {"- $_"}
        ''
        '## Limites'
        ''
        'A suíte exercita os downloads com respostas simuladas. A cópia OEM usa um pacote local. O teste de comunicação entre processos roda sem elevação.'
        ''
        'O diagnóstico com UAC, a instalação de drivers, os pontos de restauração e a reversão real precisam de validação separada.'
    )
    $summary | Set-Content (Join-Path $run 'Resumo.md') -Encoding utf8
    $results|Format-Table|Out-Host
    Write-Host "Relatorios em $run"
    Write-Host 'O teste elevado, a instalacao e a restauracao de drivers ficam fora desta rotina.'
    if($results.Estado -contains 'Falha'){exit 1}
    if($results.Estado -contains 'Pendente'){exit 2}
}finally{Pop-Location}
