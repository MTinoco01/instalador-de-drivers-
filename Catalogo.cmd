@echo off
setlocal
cd /d "%~dp0"
if exist "dist\native-tested.flag" if exist "dist\CatalogService.exe" goto native
cd /d "%~dp0dist-managed" || exit /b 1
goto run
:native
cd /d "%~dp0dist" || exit /b 1
:run
CatalogService.exe 47831 --password-key
if errorlevel 1 pause
