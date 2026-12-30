@echo off
setlocal
cd /d "%~dp0"
echo SaarOSS PDF Editor 1.0.0 - Windows x64
where dotnet >nul 2>nul || (echo .NET 10 SDK fehlt / required & exit /b 1)
dotnet restore src\SaarOSS.csproj -p:LocalLinkPack=true --locked-mode || exit /b 1
dotnet publish src\SaarOSS.csproj -c Release --no-restore -p:LocalLinkPack=true -o publish || exit /b 1
set "report=Test-%RANDOM%-%RANDOM%"
start "" /wait "publish\SaarOSS.PDF.exe" --test "%report%"
if errorlevel 1 (echo Fehler / Failed & exit /b 1)
type "%report%\Test.txt"
if not exist ".tools\wix.exe" dotnet tool install wix --version 5.0.2 --tool-path ".tools"
if not exist ".tools\wix.exe" exit /b 1
".tools\wix.exe" build Setup.wxs -arch x64 -o SaarOSS-PDF-Editor-1.0.0-x64.msi || exit /b 1
certutil -hashfile publish\SaarOSS.PDF.exe SHA256
certutil -hashfile SaarOSS-PDF-Editor-1.0.0-x64.msi SHA256
echo Fertig / Done
