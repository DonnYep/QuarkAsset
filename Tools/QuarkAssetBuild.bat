@echo off
rem QuarkAsset v2 one-click build (Windows wrapper; arguments are forwarded to the PowerShell script)
rem Usage: Tools\QuarkAssetBuild.bat -Target Android -Version 1.0.5
rem Requires UNITY_PATH env var, or pass -UnityPath explicitly.
setlocal
set "SCRIPT=%~dp0QuarkAssetBuild.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -File "%SCRIPT%" %*
exit /b %ERRORLEVEL%
