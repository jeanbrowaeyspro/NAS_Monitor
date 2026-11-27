@echo off
rem Produit dist\NAS_Monitor.exe, seul fichier livré :
rem   lanceur .NET Framework 4.8 qui embarque l'application NAS_Monitor.App.exe
rem   (exe unique sans runtime embarqué ; le lanceur vérifie le runtime .NET Desktop 10).
setlocal
chcp 65001 >nul
cd /d "%~dp0"
set APP=build\app
set LAUNCHER=build\launcher
if not exist assets\icon.ico (
    dotnet run build_tools\MakeIcon.cs || exit /b 1
)
if exist %APP% rmdir /s /q %APP%
if exist %LAUNCHER% rmdir /s /q %LAUNCHER%
if exist dist rmdir /s /q dist
dotnet publish src\NasMonitor -c Release -o %APP% || exit /b 1
dotnet publish src\NasMonitor.Launcher -c Release -o %LAUNCHER% "-p:AppExe=%CD%\%APP%\NAS_Monitor.App.exe" || exit /b 1
mkdir dist
copy /y %LAUNCHER%\NAS_Monitor.exe dist\ >nul || exit /b 1
rem Empreinte SHA-256 publiée à côté de l'exe : vérifiée par la mise à jour automatique.
powershell -NoProfile -Command "$h=(Get-FileHash dist\NAS_Monitor.exe -Algorithm SHA256).Hash.ToLower(); [IO.File]::WriteAllText('dist\NAS_Monitor.exe.sha256', $h + '  NAS_Monitor.exe')" || exit /b 1
echo.
echo Exécutable : dist\NAS_Monitor.exe
