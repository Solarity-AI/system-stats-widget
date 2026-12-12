@echo off
rem SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
rem SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
rem Removes HW Widget: its Startup shortcut (and the Run value older versions used), its settings, its hourly release
rem check (PowerShell for that step only) and, with 1 admin prompt, the optional CPU temperature helper.
rem Exit code 0 = removed, 5 = removed but the CPU temperature helper is still installed.
setlocal
set "DIR=%LOCALAPPDATA%\HWWidget"
set "APPDIR=%LOCALAPPDATA%\Programs\HW Widget"
echo Removing HW Widget...
taskkill /IM HWWidget.exe /F >nul 2>&1
set "EXE=%APPDIR%\HWWidget.exe"
if exist "%EXE%" goto run
rem The exe in the old folder (versions up to 1.2.1) never runs here: 1.0 and 1.1 ignore --uninstall and would just
rem open the widget. The exe below removes the startup entries of every version, and the old folder goes at the end.
set "EXE=%~dp0windows\bin\HWWidget.exe"
if exist "%EXE%" goto run
rem The installed exe is gone (for example removed by an antivirus): build a temporary one from this folder.
rem call expands %% signs a second time, so the paths reach build.cmd through variables (a folder name may hold %).
set "BUILD=%~dp0windows\build.cmd"
call "%%BUILD%%" "%%EXE%%" >nul
if errorlevel 1 goto manual
:run
start "" /wait "%EXE%" --uninstall
set "RC=%errorlevel%"
rem 0 = removed. Any other code runs the cleanup below: 5 can be the widget's "helper still installed" or a start
rem Windows refused ("Access is denied"), and the cleanup is safe to repeat. It sets 5 again while the helper is there.
if not "%RC%"=="0" goto manual
goto files
:manual
set "RC=0"
schtasks /Delete /TN "HW Widget watchdog" /F >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v HWWidget /f >nul 2>&1
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\HW Widget.lnk" >nul 2>&1
if exist "%ProgramFiles%\HWWidget\HWWidgetSensor.exe" set "RC=5"
:files
if exist "%DIR%" rmdir /s /q "%DIR%"
if exist "%APPDIR%" rmdir /s /q "%APPDIR%"
if "%RC%"=="5" goto helperleft
echo OK   HW Widget removed.
goto end
:helperleft
echo WARN HW Widget removed, but the CPU temperature helper is still installed. Run this again and click Yes on the admin prompt.
:end
rem The hourly release check goes too: its task "HW Widget release update" and its folder. An install by that check runs
rem from a folder inside its own, and the widget's Uninstall item runs this file from there, so turning it off can delete
rem this very file. cmd reads a batch file line by line: everything from here on is 1 block, read before it runs, and
rem (goto) ends the file without reading it again while the exit code still reaches the caller.
set "UPD=%LOCALAPPDATA%\Solarity\widget-updates\hw-widget\widget-release-update.ps1"
if defined SOLARITY_WIDGET_UPDATE_HOME set "UPD=%SOLARITY_WIDGET_UPDATE_HOME%\hw-widget\widget-release-update.ps1"
set "PSEXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
set "UPDTASK=HW Widget release update"
rem Out of this folder first, so it can go too.
cd /d "%TEMP%" >nul 2>&1
(
    if exist "%UPD%" "%PSEXE%" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%UPD%" -Unregister -Widget "HW Widget" >nul 2>&1
    schtasks /Query /TN "%UPDTASK%" >nul 2>&1 && schtasks /Delete /TN "%UPDTASK%" /F >nul 2>&1
    schtasks /Query /TN "%UPDTASK%" >nul 2>&1 && echo WARN The hourly check for new releases could not be removed: delete the task "%UPDTASK%" in Task Scheduler.
    pause
    (goto) 2>nul & exit /b %RC%
)
