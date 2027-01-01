@echo off
setlocal

pushd "%~dp0" || exit /b 1

dotnet clean CrushConquerAndExterminate.slnx
if %errorlevel% equ 0 dotnet build CrushConquerAndExterminate.slnx

set "result=%errorlevel%"
popd
exit /b %result%
