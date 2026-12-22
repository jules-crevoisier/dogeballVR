@echo off
powershell.exe -NoProfile -File "%~dp0tools\Jouer-PC.ps1" %*
if errorlevel 1 pause
