@echo off
title Optimize BCDEdit
echo Optimizing BCD settings...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
bcdedit /set {current} disabledynamictick yes >nul
bcdedit /set {current} useplatformtick no >nul
bcdedit /set {current} tscsyncpolicy Enhanced >nul 2>&1
bcdedit /set {current} bootmenupolicy legacy >nul
bcdedit /set {current} quietboot yes >nul
bcdedit /set {current} bootux disabled >nul
bcdedit /timeout 3 >nul
echo BCD settings optimized.
pause
