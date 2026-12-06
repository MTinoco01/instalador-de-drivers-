param(
    [ValidateSet('x64','ARM64')] [string]$Arch = $(if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq 'Arm64') {'ARM64'} else {'x64'}),
    [ValidateSet('Debug','Release')] [string]$Configuration = 'Release',
    [switch]$Run
)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $msbuild=(Get-Command MSBuild.exe -ErrorAction SilentlyContinue).Source
    if (!$msbuild) {
        $vswhere=Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path $vswhere) { $msbuild=& $vswhere -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1 }
    }
    if (!$msbuild) { throw 'Instale o MSBuild com ferramentas C++ e Windows SDK. Consulte README.md.' }
    if (!(Get-Command dotnet.exe -ErrorAction Ignore)) { throw 'Instale o SDK .NET 10.' }
    & $msbuild 'NativeBridge\NativeBridge.vcxproj' /m "/p:Platform=$Arch" "/p:Configuration=$Configuration"
    if ($LASTEXITCODE) { throw 'Falha no NativeBridge.' }
    foreach ($project in 'Ui','InstallerWorker','CatalogService','Tests') {
        & dotnet build "$project\$project.csproj" -c $Configuration "-p:Platform=$Arch"
        if ($LASTEXITCODE) { throw "Falha ao compilar $project." }
    }
    $rid='win-'+$Arch.ToLowerInvariant()
    $output="bin\$Arch\$Configuration\net10.0-windows\$rid"
    if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString() -eq $Arch) {
        & ".\Tests\$output\Tests.exe"
        if ($LASTEXITCODE) { throw 'Falha nos testes.' }
        if ($Run) { & ".\Ui\$output\Ui.exe" }
    } else { Write-Warning "Compilação cruzada. Execute Tests\$output\Tests.exe no Windows $Arch." }
    Write-Host "Interface em Ui\$output\Ui.exe"
} finally { Pop-Location }

