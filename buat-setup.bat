@echo off
setlocal
cd /d "%~dp0"
set "DOTNET=dotnet"
set "ISCC="

echo ==============================
echo   Membuat IslandBar-Setup.exe
echo ==============================
echo.

REM --- 1. .NET SDK ---
dotnet --list-sdks 2>nul | findstr /r "[0-9]" >nul
if errorlevel 1 (
  echo Memasang .NET 10 SDK ^(hanya sekali^)...
  winget install --id Microsoft.DotNet.SDK.10 -e --silent --accept-package-agreements --accept-source-agreements
  set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
)

REM --- 2. Inno Setup, pembuat file pemasang ---
call :cari
if not defined ISCC (
  echo Memasang Inno Setup ^(hanya sekali^)...
  winget install --id JRSoftware.InnoSetup -e -s winget --silent --accept-package-agreements --accept-source-agreements
  call :cari
)
if not defined ISCC (
  echo.
  echo Inno Setup tidak ditemukan. Pasang dari https://jrsoftware.org/isdl.php lalu jalankan file ini lagi.
  pause
  exit /b 1
)

REM --- 3. Bangun aplikasinya ---
echo Membangun IslandBar ...
if exist "dist\IslandBar.exe" del /q "dist\IslandBar.exe"
if exist "dist\IslandBar-Setup.exe" del /q "dist\IslandBar-Setup.exe"
"%DOTNET%" publish -c Release -o dist
if errorlevel 1 goto gagal
if not exist "dist\IslandBar.exe" goto gagal

REM --- 4. Kemas jadi satu file setup ---
echo.
echo Mengemas file setup, bisa memakan waktu satu sampai dua menit ...
"%ISCC%" /Qp "setup\IslandBar.iss"
if errorlevel 1 goto gagal
if not exist "dist\IslandBar-Setup.exe" goto gagal

echo.
echo Selesai: %CD%\dist\IslandBar-Setup.exe
explorer /select,"%CD%\dist\IslandBar-Setup.exe"
pause
exit /b 0

:gagal
echo.
echo Gagal. Kirim pesan error di atas supaya bisa diperbaiki.
pause
exit /b 1

:cari
for %%p in (
  "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
  "%ProgramFiles%\Inno Setup 7\ISCC.exe"
  "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
  "%ProgramFiles%\Inno Setup 6\ISCC.exe"
  "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
) do if exist %%p set "ISCC=%%~p"
exit /b 0
