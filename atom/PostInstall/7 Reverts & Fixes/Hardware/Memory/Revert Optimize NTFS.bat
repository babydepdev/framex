@echo off
title Revert NTFS Optimization
echo Reverting NTFS settings to defaults...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
fsutil behavior set memoryusage 0 >nul
fsutil behavior set disablelastaccess 0 >nul
fsutil behavior set disable8dot3 0 >nul
echo NTFS settings reverted.
pause
