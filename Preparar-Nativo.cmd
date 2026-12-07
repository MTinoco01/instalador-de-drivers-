@echo off
setlocal
cd /d "%~dp0"
set "PS7=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
if not exist "%PS7%" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%PS7%" set "PS7=pwsh.exe"
"%PS7%" -NoLogo -NoProfile -File "%~dp0Preparar-Nativo.ps1"
if errorlevel 1 (
 echo A compilacao nativa nao terminou. A versao gerenciada continua disponivel.
 pause
 exit /b 1
)
pause

