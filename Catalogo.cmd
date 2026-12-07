@echo off
cd /d "%~dp0dist-managed"
CatalogService.exe 47831 --password-key
if errorlevel 1 pause
