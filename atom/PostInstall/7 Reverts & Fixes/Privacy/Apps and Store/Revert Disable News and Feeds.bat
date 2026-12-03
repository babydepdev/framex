@echo off
title Revert Disable News and Feeds
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Re-enabling News and Feeds...
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds" /v "EnableFeeds" /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft" /v "AllowNewsAndInterests" /f >nul 2>&1
echo Done.
pause
