@echo off
setlocal
cd /d "%~dp0"
set "PS7=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
if not exist "%PS7%" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%PS7%" set "PS7=pwsh.exe"
"%PS7%" -NoLogo -NoProfile -Command "if (([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){exit 1}"
if errorlevel 1 (
 echo Abra este arquivo como usuario comum. Apenas a copia protegida solicita UAC.
 pause
 exit /b 1
)
"%PS7%" -NoLogo -NoProfile -File "%~dp0Provisionar-Laboratorio.ps1"
if errorlevel 1 (
 echo O auxiliar nao foi configurado. Confira o erro acima.
 pause
 exit /b 1
)
call "%~dp0Abrir-Instalado.cmd"

