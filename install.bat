@echo off
setlocal
cd /d "%~dp0"
set "TARGET=%LOCALAPPDATA%\IslandBar"
set "DOTNET=dotnet"

echo ==============================
echo   Pemasangan IslandBar
echo ==============================
echo.

REM --- 1. Pastikan .NET SDK ada (dipasang otomatis kalau belum) ---
dotnet --list-sdks 2>nul | findstr /r "[0-9]" >nul
if errorlevel 1 (
  echo Memasang .NET 10 SDK ^(hanya sekali, butuh internet, mohon tunggu^)...
  winget install --id Microsoft.DotNet.SDK.10 -e --silent --accept-package-agreements --accept-source-agreements
  set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
)

"%DOTNET%" --list-sdks 2>nul | findstr /r "[0-9]" >nul
if errorlevel 1 (
  echo.
  echo Gagal memasang .NET SDK otomatis.
  echo Pasang manual dari https://aka.ms/dotnet/download ^(SDK 10, x64^), lalu jalankan install.bat lagi.
  pause
  exit /b 1
)

REM --- 2. Tutup versi lama kalau sedang berjalan ---
taskkill /im IslandBar.exe /f >nul 2>nul

REM --- 3. Bangun langsung ke folder pemasangan ---
echo Membangun IslandBar ...
"%DOTNET%" publish -c Release -o "%TARGET%"
if not exist "%TARGET%\IslandBar.exe" (
  echo.
  echo Build gagal. Kirim pesan error di atas supaya bisa diperbaiki.
  pause
  exit /b 1
)

REM --- 4. Pintasan di Start Menu ---
powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs')+'\IslandBar.lnk'); $s.TargetPath='%TARGET%\IslandBar.exe'; $s.Save()"

REM --- 5. Jalankan ---
start "" "%TARGET%\IslandBar.exe"

echo.
echo Selesai! IslandBar terpasang di %TARGET% dan sudah berjalan.
echo Klik kanan ikon IslandBar di tray untuk mengaktifkan "Jalankan saat Windows start".
pause
