@echo off
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
REG ADD "HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot" /v AllowWindowsCopilot /t REG_DWORD /d 0 /f >nul 2>&1
exit
