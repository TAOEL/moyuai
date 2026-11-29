@echo off
setlocal EnableExtensions
chcp 65001 >nul
title Moyu.Cdr Installer

set "HERE=%~dp0"

echo ================================================
echo   Moyu.Cdr - ZIP release installer
echo ================================================
echo.
echo Install directory: %LOCALAPPDATA%\Moyu.Cdr
echo.

rem ???????????App ?????????????????????
if not exist "%HERE%App\Moyu.Cdr.Host.dll" (
  echo [ERROR] App\Moyu.Cdr.Host.dll not found.
  echo [ERROR] Please extract the whole zip package before running install.cmd.
  echo.
  pause
  exit /b 2
)

rem ?????????????????? ExecutionPolicy?
powershell -NoProfile -ExecutionPolicy Bypass -File "%HERE%Install-Moyu.Cdr.Release.ps1" -PackageRoot "%HERE%." -Force %*
set "RC=%ERRORLEVEL%"

echo.
if "%RC%"=="0" (
  echo Install completed. CorelDRAW may be started now.
) else if "%RC%"=="3" (
  echo Install blocked: please close CorelDRAW completely and run again.
) else (
  echo Install failed. Exit code: %RC%
)
echo.
pause
exit /b %RC%
