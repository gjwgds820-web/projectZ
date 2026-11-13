@echo off
setlocal
title Connect ProjectZ to Codex
set "PROJECTZ_UNITY_CLI=C:\Users\PC1\AppData\Local\Unity\bin\unity.exe"
set "PROJECTZ_UNITY_ROOT=D:\project\projectZ\Client"
if not exist "%PROJECTZ_UNITY_CLI%" goto cli_missing
echo Registering ProjectZ in Codex MCP settings...
"%PROJECTZ_UNITY_CLI%" mcp configure codex --project-path "%PROJECTZ_UNITY_ROOT%"
if errorlevel 1 goto setup_failed
echo.
echo Checking the running Unity Editor...
"%PROJECTZ_UNITY_CLI%" command --project-path "%PROJECTZ_UNITY_ROOT%" "editor status" --json
if errorlevel 1 goto editor_unavailable
echo.
echo Reading open scenes without modifying the project...
"%PROJECTZ_UNITY_CLI%" command --project-path "%PROJECTZ_UNITY_ROOT%" "scene list_open" --json
if errorlevel 1 goto editor_unavailable
echo.
echo SUCCESS: Codex MCP settings saved and ProjectZ scene read succeeded.
echo Restart the Codex desktop app, then check the unity MCP server.
pause
exit /b 0

:editor_unavailable
echo.
echo Codex settings were saved, but the Editor connection is not verified.
echo Review the error above. If it says Command Not Found, the server was reached.
echo If it says no instance was found, open Unity and select Window ^> Pipeline ^> Start Server.
echo Run this file again after the server has started.
pause
exit /b 2

:setup_failed
echo.
echo MCP settings could not be saved. Review the error above.
echo Run this file from your normal Windows desktop account.
pause
exit /b 1

:cli_missing
echo Unity CLI was not found at the expected path.
pause
exit /b 3
