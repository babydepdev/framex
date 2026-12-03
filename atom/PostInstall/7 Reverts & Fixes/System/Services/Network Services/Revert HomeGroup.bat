@echo off
title Revert HomeGroup
echo Reverting HomeGroup...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
sc config HomeGroupListener start= demand >nul
sc config HomeGroupProvider start= demand >nul
sc start HomeGroupListener >nul 2>&1
sc start HomeGroupProvider >nul 2>&1
echo HomeGroup reverted.
pause