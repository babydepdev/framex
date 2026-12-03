@echo off
title Disable Hyper-V
echo Disabling Hyper-V...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
reg add "HKLM\SOFTWARE\Policies\Microsoft\Windows\Hypervisor" /v "DisableHypervisor" /t REG_DWORD /d 1 /f >nul 2>&1
reg add "HKLM\SYSTEM\CurrentControlSet\Services\HvHost" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmickvpexchange" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicguestinterface" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicshutdown" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicheartbeat" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicvmsession" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicrdv" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmictimesync" /v "Start" /t REG_DWORD /d 4 /f >nul
reg add "HKLM\SYSTEM\CurrentControlSet\Services\vmicvss" /v "Start" /t REG_DWORD /d 4 /f >nul
sc config HvHost start= disabled >nul 2>&1
sc config vmickvpexchange start= disabled >nul 2>&1
sc config vmicguestinterface start= disabled >nul 2>&1
sc config vmicshutdown start= disabled >nul 2>&1
sc config vmicheartbeat start= disabled >nul 2>&1
sc config vmicvmsession start= disabled >nul 2>&1
sc config vmicrdv start= disabled >nul 2>&1
sc config vmictimesync start= disabled >nul 2>&1
sc config vmicvss start= disabled >nul 2>&1
echo Hyper-V disabled.
pause
