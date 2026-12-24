@echo off
rem Régie de salle Dogeball VR, casque branché en USB (aucune installation : ce dossier suffit).
rem Relie le port 39710 du Quest au PC (adb reverse), lance la régie, puis retire la liaison à la fermeture.
setlocal
set "ADB="
for %%P in ("%ProgramFiles%\Meta Quest Developer Hub\resources\bin\adb.exe" "%ProgramFiles%\Meta VR Developer Hub\resources\bin\adb.exe" "%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe") do if exist %%P set "ADB=%%~P"
if not defined ADB for %%A in (adb.exe) do if not "%%~$PATH:A"=="" set "ADB=%%~$PATH:A"
if not defined ADB (
  echo adb introuvable : installe Meta Quest Developer Hub ou lance Regie-WiFi.cmd.
  pause
  exit /b 1
)
"%ADB%" reverse tcp:39710 tcp:39710
if errorlevel 1 (
  echo Casque non vu en USB : branche le Quest et autorise le debogage USB dans le casque.
  pause
  exit /b 1
)
start "" /wait "%~dp0Dogeball-Regie.exe" --resolution 1600x900
"%ADB%" reverse --remove tcp:39710
