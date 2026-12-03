@echo off
title Optimize NTFS
echo Optimizing NTFS settings...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
fsutil behavior set memoryusage 2 >nul
fsutil behavior set disablelastaccess 1 >nul
fsutil behavior set disable8dot3 1 >nul
echo NTFS optimized.
pause
