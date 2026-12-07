@echo off
setlocal
cd /d "%~dp0"
set "ARCH=x64"
if /i "%PROCESSOR_ARCHITECTURE%"=="ARM64" set "ARCH=ARM64"
if /i "%PROCESSOR_ARCHITEW6432%"=="ARM64" set "ARCH=ARM64"
set "NATIVE=Tests\bin\%ARCH%\Release\net10.0-windows\win-%ARCH%\Tests.exe"
echo Testes locais em pastas temporarias. Nenhum driver sera instalado.
if exist "dist\native-tested.flag" goto native
if not exist "artifacts\managed-tests\Tests.exe" (
 echo Compile a suite gerenciada com build.ps1 -ManagedOnly.
 exit /b 1
)
echo Executando suite gerenciada.
"artifacts\managed-tests\Tests.exe" --managed --require-current-sqlite --catalog-dir "%CD%\dist-managed" --copy-test
goto result
:native
if not exist "%NATIVE%" (
 echo Recompile a suite com Preparar-Nativo.cmd.
 exit /b 1
)
fc /b "dist\NativeBridge.dll" "Tests\bin\%ARCH%\Release\net10.0-windows\win-%ARCH%\NativeBridge.dll" >nul
if errorlevel 1 (
 echo A DLL publicada diverge da copia de teste. Execute Preparar-Nativo.cmd.
 exit /b 1
)
echo Executando suite nativa %ARCH%.
"%NATIVE%" --require-current-sqlite --catalog-dir "%CD%\dist" --copy-test
:result
set "RESULT=%ERRORLEVEL%"
if "%RESULT%"=="0" echo Testes concluidos. A instalacao de drivers exige validacao separada.
if not "%RESULT%"=="0" echo Falha nos testes. Confira o erro acima.
if /i not "%~1"=="--sem-pausa" pause
exit /b %RESULT%
