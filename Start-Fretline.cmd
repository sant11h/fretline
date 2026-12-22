@echo off
cd /d "%~dp0"
if not exist "artifacts\Fretline\Fretline.exe" (
    dotnet publish Desktop -c Release -r win-x64 --self-contained true -o artifacts\Fretline
    if errorlevel 1 (
        pause
        exit /b 1
    )
)
start "" "artifacts\Fretline\Fretline.exe"
