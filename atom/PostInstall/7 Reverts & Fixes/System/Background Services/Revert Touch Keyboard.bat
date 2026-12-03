@echo off
title Revert Touch Keyboard
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Touch Keyboard...
sc config TabletInputService start= demand >nul
reg delete "HKLM\SOFTWARE\Policies\Microsoft\TabletPC" /v "PreventHandwritingDataSharing" /f >nul 2>&1
echo Done.
pause
