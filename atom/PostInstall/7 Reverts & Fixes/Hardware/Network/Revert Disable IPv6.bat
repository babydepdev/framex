@echo off
title Revert IPv6
echo Enabling IPv6...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters" /v "DisabledComponents" /t REG_DWORD /d 0 /f >nul
netsh interface ipv6 set global defaultcurhoplimit=64 >nul 2>&1
echo IPv6 enabled. Restart required.
pause
