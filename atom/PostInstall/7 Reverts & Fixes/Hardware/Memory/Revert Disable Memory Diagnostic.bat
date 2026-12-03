@echo off
title Revert Memory Diagnostic
echo Enabling Memory Diagnostic tasks...
net session >nul 2>&1
if %errorLevel% neq 0 (
    echo Please run as Administrator!
    pause
    exit /b 1
)
schtasks /Change /TN "Microsoft\Windows\MemoryDiagnostic\ProcessMemoryDiagnosticEvents" /Enable >nul 2>&1
schtasks /Change /TN "Microsoft\Windows\MemoryDiagnostic\RunFullMemoryDiagnostic" /Enable >nul 2>&1
echo Memory Diagnostic tasks enabled.
pause
