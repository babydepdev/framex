@echo off
title Revert Compact
echo Uncompacting files...
net session >nul 2>&1
if %errorLevel% neq 0 (
    powershell start -verb runas '%0' am_admin & exit
)
compact /u /s /i /a "%SystemDrive%\Windows\*"
compact /u /s /i /a "%SystemDrive%\Program Files\*"
compact /u /s /i /a "%SystemDrive%\Program Files (x86)\*"
compact /u /s /i /a "C:\ProgramData\*"
exit
