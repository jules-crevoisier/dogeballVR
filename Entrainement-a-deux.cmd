@echo off
powershell.exe -NoProfile -File "%~dp0tools\Salle-PC.ps1" -ReseauLocal -Tribunes -Intercepteur -Binome
if errorlevel 1 pause
