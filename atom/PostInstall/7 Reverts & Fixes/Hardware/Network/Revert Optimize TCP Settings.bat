@echo off
title Revert TCP Settings
echo Reverting TCP settings to defaults...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh int tcp set global autotuninglevel=normal >nul
netsh int tcp set global chimney=enabled >nul
netsh int tcp set global rss=enabled >nul
netsh int tcp set global netdma=enabled >nul
netsh int tcp set global dca=enabled >nul
netsh int tcp set global timestamps=default >nul
netsh int tcp set global ecncapability=default >nul
netsh int tcp set global initialRto=3000 >nul
netsh int tcp set global rsc=enabled >nul
netsh int tcp set global maxsynretransmissions=4 >nul
netsh int tcp set global nonsackrttresiliency=default >nul
netsh int tcp set global fastopen=disabled >nul
netsh int tcp set global hystart=enabled >nul
netsh int tcp set global pacingprofile=off >nul
echo TCP settings reverted to defaults.
pause
