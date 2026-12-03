@echo off
title Revert AutoDeleteTemp - Warning Only
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo ==============================================
echo Cannot undo file deletion. This tweak permanently
echo removed temporary files from your system.
echo ==============================================
echo If needed, temporary files will be recreated
echo automatically by Windows and apps over time.
pause
exit
