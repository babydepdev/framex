@echo off
title Optimize TCP Settings
echo Optimizing TCP settings...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
netsh int tcp set global autotuninglevel=disabled >nul
netsh int tcp set global chimney=disabled >nul
netsh int tcp set global rss=enabled >nul
netsh int tcp set global netdma=disabled >nul
netsh int tcp set global dca=disabled >nul
netsh int tcp set global timestamps=disabled >nul
netsh int tcp set global ecncapability=disabled >nul
netsh int tcp set global initialRto=2000 >nul
netsh int tcp set global rsc=disabled >nul
netsh int tcp set global maxsynretransmissions=2 >nul
netsh int tcp set global nonsackrttresiliency=disabled >nul
netsh int tcp set global fastopen=enabled >nul
netsh int tcp set global hystart=disabled >nul
netsh int tcp set global pacingprofile=off >nul
echo TCP settings optimized.
pause
