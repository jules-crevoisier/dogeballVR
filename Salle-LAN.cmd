@echo off
powershell.exe -NoProfile -File "%~dp0tools\Salle-PC.ps1" -ReseauLocal
if errorlevel 1 pause
