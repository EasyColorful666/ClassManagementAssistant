@echo off
chcp 936 >nul 2>nul
cd /d "%~dp0"
echo 正在解除本文件夹内所有文件的安全锁定（Windows 会拦从别的电脑拷来的程序）...
echo.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$p = (Get-Location).Path; Get-ChildItem -LiteralPath $p -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue; Write-Host '解除完成。'"
echo.
echo 现在双击 ClassManagementAssistant.exe 试试。
echo.
pause
