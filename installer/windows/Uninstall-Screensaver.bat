@echo off
setlocal
echo.
echo   Removing Vesper Windows Screensaver...
echo.

set "DEST=%LOCALAPPDATA%\Vesper\Vesper.scr"

for /f "tokens=2,*" %%A in ('reg query "HKCU\Control Panel\Desktop" /v SCRNSAVE.EXE 2^>nul ^| find /i "SCRNSAVE.EXE"') do (
    set "CUR=%%B"
)

if /i "%CUR%"=="%DEST%" (
    reg delete "HKCU\Control Panel\Desktop" /v SCRNSAVE.EXE /f >nul 2>&1
    echo   Unregistered Vesper from Windows Screen Saver settings.
) else (
    echo   Active screensaver is not %DEST% (left unchanged).
)

if exist "%DEST%" (
    del /f /q "%DEST%" >nul 2>&1
    echo   Removed %DEST%.
)

echo.
echo   Done. (Your settings in %%APPDATA%%\Vesper were kept.)
echo.
pause
