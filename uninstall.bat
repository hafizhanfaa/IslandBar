@echo off
REM Dipasang lewat IslandBar-Setup.exe: pakai penghapusnya supaya tidak tersisa di daftar aplikasi Windows
if exist "%LOCALAPPDATA%\IslandBar\unins000.exe" start "" "%LOCALAPPDATA%\IslandBar\unins000.exe" & exit /b
taskkill /im IslandBar.exe /f >nul 2>nul
rmdir /s /q "%LOCALAPPDATA%\IslandBar" 2>nul
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\IslandBar.lnk" 2>nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v IslandBar /f >nul 2>nul

REM Kembalikan jeda startup Windows bila IslandBar pernah mengubahnya
set "SER=HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize"
set "PREV="
for /f "tokens=3" %%v in ('reg query "HKCU\Software\IslandBar" /v StartupDelayPrev 2^>nul ^| findstr StartupDelayPrev') do set "PREV=%%v"
if defined PREV reg query "%SER%" /v StartupDelayInMSec 2>nul | findstr /e /c:"0x0" >nul || set "PREV="
if "%PREV%"=="none" reg delete "%SER%" /v StartupDelayInMSec /f >nul 2>nul
if defined PREV if not "%PREV%"=="none" reg add "%SER%" /v StartupDelayInMSec /t REG_DWORD /d %PREV% /f >nul 2>nul

reg delete "HKCU\Software\IslandBar" /f >nul 2>nul
echo IslandBar sudah dihapus.
pause
