@echo off
chcp 936 >nul 2>nul
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "LOG=诊断结果.txt"

echo 正在收集信息，大约需要 20 秒，请不要关窗口...
echo.

> "%LOG%" echo ===== 班级管理助手 启动诊断 =====
>> "%LOG%" echo 时间: %date% %time%
>> "%LOG%" echo 所在目录: %CD%
>> "%LOG%" echo.

>> "%LOG%" echo [1] 系统信息
>> "%LOG%" echo 处理器架构: %PROCESSOR_ARCHITECTURE%
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v ProductName >> "%LOG%" 2>&1
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v DisplayVersion >> "%LOG%" 2>&1
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v CurrentBuildNumber >> "%LOG%" 2>&1
reg query "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion" /v UBR >> "%LOG%" 2>&1
>> "%LOG%" echo.

>> "%LOG%" echo [2] 主程序文件
if exist "ClassManagementAssistant.exe" (
    for %%A in ("ClassManagementAssistant.exe") do >> "%LOG%" echo 存在  大小 %%~zA 字节  时间 %%~tA
) else (
    >> "%LOG%" echo 缺失：解压不完整，请重新解压整个压缩包
)

>> "%LOG%" echo 同目录文件数:
set /a CNT=0
for %%F in (*) do set /a CNT+=1
>> "%LOG%" echo !CNT! 个

if exist "dictation" (>> "%LOG%" echo dictation 文件夹: 有) else (>> "%LOG%" echo dictation 文件夹: 缺失)
if exist "piper" (>> "%LOG%" echo piper 文件夹: 有) else (>> "%LOG%" echo piper 文件夹: 缺失)
>> "%LOG%" echo.

>> "%LOG%" echo [3] 磁盘和临时目录
>> "%LOG%" echo TEMP=%TEMP%
if exist "%TEMP%" (>> "%LOG%" echo 临时目录: 可访问) else (>> "%LOG%" echo 临时目录: 不存在或不可访问)
>> "%LOG%" echo 磁盘空间要求: 解压后约 320MB，建议 C 盘留 1GB 以上
>> "%LOG%" echo.

>> "%LOG%" echo [4] 尝试启动，最多等 20 秒
tasklist /FI "IMAGENAME eq ClassManagementAssistant.exe" 2>nul | find /i "ClassManagementAssistant.exe" >nul
if not errorlevel 1 (
    >> "%LOG%" echo 注意：已经有一个进程在跑
)

start "" "ClassManagementAssistant.exe"

set /a N=0
:WAIT
ping -n 3 127.0.0.1 >nul 2>nul
set /a N+=1
tasklist /FI "IMAGENAME eq ClassManagementAssistant.exe" 2>nul | find /i "ClassManagementAssistant.exe" >nul
if not errorlevel 1 (
    >> "%LOG%" echo 进程已出现（约 !N! 次检查，每次 2 秒）
    goto STARTED
)
if !N! lss 10 goto WAIT
>> "%LOG%" echo 20 秒内进程始终没出现：启动阶段就失败了
>> "%LOG%" echo 常见原因：系统版本太老、杀毒软件拦截、文件被锁、解压不完整
:STARTED
>> "%LOG%" echo.

>> "%LOG%" echo [5] 程序自己写的日志
set "DD=%APPDATA%\ClassManagementAssistant"
>> "%LOG%" echo 数据目录: %DD%
if exist "%DD%\startup.log" (
    copy /y "%DD%\startup.log" "日志_startup.txt" >nul 2>nul
    >> "%LOG%" echo 已复制 日志_startup.txt
) else (
    >> "%LOG%" echo 没有 startup.log（说明程序还没跑到写日志那一步）
)
if exist "%DD%\startup-error.log" (
    copy /y "%DD%\startup-error.log" "日志_错误.txt" >nul 2>nul
    >> "%LOG%" echo 已复制 日志_错误.txt
)
if exist "%CD%\startup.log" copy /y "%CD%\startup.log" "日志_目录内_startup.txt" >nul 2>nul
if exist "%CD%\startup-error.log" copy /y "%CD%\startup-error.log" "日志_目录内_错误.txt" >nul 2>nul
>> "%LOG%" echo.
>> "%LOG%" echo ===== 诊断结束 =====

echo.
echo 诊断完成，结果已保存到：
echo    %CD%\诊断结果.txt
echo.
echo 请把这个「诊断结果.txt」发给开发者。
echo.
type "%LOG%"
echo.
pause
