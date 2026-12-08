@echo off
setlocal
cd /d "%~dp0"
if /i "%~1"=="--projeto" goto projeto
if not exist "artifacts\preview\atual.txt" goto projeto
call "%~dp0Abrir-Previa.cmd"
exit /b %errorlevel%
:projeto
if exist "dist\native-tested.flag" if exist "dist\Ui.exe" (
 start "" "%~dp0dist\Ui.exe"
 exit /b
)
if exist "dist-managed\Ui.exe" (
 start "" "%~dp0dist-managed\Ui.exe"
 exit /b
)
set "PS7=%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
if not exist "%PS7%" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%PS7%" set "PS7=pwsh.exe"
"%PS7%" -NoLogo -NoProfile -STA -File "%~dp0Inventario.ps1"
if errorlevel 1 pause


