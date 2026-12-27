@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul || (echo Please install the .NET SDK first: https://dotnet.microsoft.com/download & pause & exit /b 1)
dotnet build src\NookLoop.csproj -c Release --no-incremental || (echo. & echo Build failed. Close NookLoop if it is running, then try again. & pause & exit /b 1)
if not exist NookLoop.exe (echo NookLoop.exe not found. & pause & exit /b 1)
start "" "%~dp0NookLoop.exe" || (echo Could not start NookLoop.exe & pause & exit /b 1)
exit /b 0
