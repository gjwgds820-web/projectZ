@echo off
setlocal
title Check ProjectZ Codex Connection
set "NO_COLOR=1"
set "PROJECTZ_UNITY_CLI=C:\Users\PC1\AppData\Local\Unity\bin\unity.exe"
set "PROJECTZ_UNITY_ROOT=D:\project\projectZ\Client"
set "PROJECTZ_REPORT_DIR=D:\project\projectZ\Document\Validation"
if not exist "%PROJECTZ_UNITY_CLI%" goto cli_missing
if not exist "%PROJECTZ_REPORT_DIR%" mkdir "%PROJECTZ_REPORT_DIR%"
echo Checking Unity Editor with a read-only command...
"%PROJECTZ_UNITY_CLI%" command --project-path "%PROJECTZ_UNITY_ROOT%" "editor status" --json > "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Status.json" 2>&1
if errorlevel 1 goto status_failed
type "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Status.json"
echo.
echo Reading currently open scenes...
"%PROJECTZ_UNITY_CLI%" command --project-path "%PROJECTZ_UNITY_ROOT%" "scene list_open" --json > "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Scenes.json" 2>&1
if errorlevel 1 goto scene_failed
type "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Scenes.json"
echo.
echo SUCCESS: ProjectZ Editor and scene queries succeeded.
echo MCP registration was already saved. Restart Codex and check the unity MCP server.
pause
exit /b 0

:status_failed
type "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Status.json"
echo.
echo Editor query failed. Diagnostic output is saved in ProjectZ_Codex_Status.json.
pause
exit /b 1

:scene_failed
type "%PROJECTZ_REPORT_DIR%\ProjectZ_Codex_Scenes.json"
echo.
echo Editor responded, but the scene query failed. Output is saved in ProjectZ_Codex_Scenes.json.
pause
exit /b 2

:cli_missing
echo Unity CLI executable not found.
pause
exit /b 3
