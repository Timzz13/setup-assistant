@echo off
title NCORP Setup Assistant

set "APP=%~dp0NCORP.SetupAssistant\bin\Release\net8.0-windows\win-x64\NCORP.SetupAssistant.exe"

if not exist "%APP%" (
    echo ERROR: NCORP Setup Assistant not found!
    echo Expected location:
    echo %APP%
    pause
    exit /b 1
)

start "" "%APP%"
exit /b 0
