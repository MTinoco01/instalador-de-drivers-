@echo off
setlocal
cd /d "%~dp0"
set "PS7=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
if not exist "%PS7%" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%PS7%" set "PS7=pwsh.exe"
echo Feche o Atualizador e o CatalogService antes de atualizar.
echo A pasta Dados sera preservada. Nenhum driver sera instalado.
"%PS7%" -NoLogo -NoProfile -File "%~dp0Atualizar-SQLite.ps1"
if errorlevel 1 (
 echo Atualizacao incompleta. Confira a mensagem acima.
 pause
 exit /b 1
)
start "" "%~dp0dist-managed\Ui.exe"
