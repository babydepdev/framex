@echo off
title Revert BCDEdit
echo Reverting BCD settings...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} disabledynamictick no >nul
bcdedit /set {current} useplatformtick yes >nul
bcdedit /set {current} tscsyncpolicy default >nul 2>&1
bcdedit /set {current} bootmenupolicy standard >nul
bcdedit /set {current} quietboot no >nul
bcdedit /set {current} bootux enabled >nul
bcdedit /timeout 30 >nul
echo BCD settings reverted.
pause