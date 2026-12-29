@echo off
dotnet run --project "%~dp0src\GameApp\GameApp.csproj" -- %*
exit /b %errorlevel%
