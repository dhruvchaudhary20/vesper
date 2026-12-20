@echo off
setlocal
echo.
echo   Installing Vesper Windows Screensaver...
echo.

set "SRC=%~dp0Vesper.scr"
if not exist "%SRC%" (
    echo   [ERROR] Vesper.scr was not found next to this script.
    pause
    exit /b 1
)

set "DEST_DIR=%LOCALAPPDATA%\Vesper"
set "DEST=%DEST_DIR%\Vesper.scr"

if not exist "%DEST_DIR%" mkdir "%DEST_DIR%"
copy /Y "%SRC%" "%DEST%" >nul
if errorlevel 1 (
    echo   [ERROR] Could not copy Vesper.scr to %DEST_DIR%.
    pause
    exit /b 1
)

reg add "HKCU\Control Panel\Desktop" /v SCRNSAVE.EXE /t REG_SZ /d "%DEST%" /f >nul
reg add "HKCU\Control Panel\Desktop" /v ScreenSaveActive /t REG_SZ /d "1" /f >nul
reg add "HKCU\Control Panel\Desktop" /v ScreenSaveTimeOut /t REG_SZ /d "300" /f >nul

echo   Installed!
echo   Path:    %DEST%
echo   Timeout: 5 minutes (change anytime in Screen Saver Settings)
echo.
echo   Opening Windows Screen Saver Settings...
start "" rundll32.exe shell32.dll,Control_RunDLL desk.cpl,,1
echo.
pause
