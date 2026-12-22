@echo off
cd /d "%~dp0"

dotnet --list-sdks 2>nul | findstr /r "[0-9]" >nul
if errorlevel 1 (
  echo .NET SDK belum terpasang di komputer ini.
  echo.
  echo Pasang dulu dengan salah satu cara:
  echo   1. Buka CMD lalu jalankan:  winget install Microsoft.DotNet.SDK.10
  echo   2. Atau unduh dari https://aka.ms/dotnet/download  ^(pilih SDK 10.0, x64^)
  echo.
  echo Setelah selesai, tutup jendela ini dan jalankan build.bat lagi.
  pause
  exit /b 1
)

echo Membuat IslandBar.exe ...
dotnet publish -c Release -o dist

if not exist "dist\IslandBar.exe" (
  echo.
  echo Build gagal. Kirim pesan error di atas supaya bisa diperbaiki.
  pause
  exit /b 1
)

echo.
echo Selesai! File siap pakai: dist\IslandBar.exe
pause
