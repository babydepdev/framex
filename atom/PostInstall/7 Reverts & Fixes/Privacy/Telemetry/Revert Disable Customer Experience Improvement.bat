@echo off
title Re-enable Customer Experience Improvement
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
sc config wersvc start= demand >nul 2>&1
echo Done.
pause
