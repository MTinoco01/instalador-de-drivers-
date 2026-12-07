@echo off
setlocal
set "APP=%ProgramFiles%\Atualizador"
if defined ProgramW6432 set "APP=%ProgramW6432%\Atualizador"
if not exist "%APP%\installed.flag" (
 echo Execute Configurar-Auxiliar.cmd primeiro.
 pause
 exit /b 1
)
start "" /D "%APP%" "%APP%\Ui.exe"
