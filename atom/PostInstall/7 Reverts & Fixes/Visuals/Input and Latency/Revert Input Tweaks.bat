@echo off
title Revert Input Tweaks
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Input Tweaks...
reg delete "HKCU\Control Panel\Mouse" /v "MouseSpeed" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseThreshold1" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseThreshold2" /f >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\mouhid\Parameters" /v "TreatAbsolutePointerAsAbsolute" /f >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\mouhid\Parameters" /v "TreatAbsoluteAsRelative" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseSensitivity" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SmoothMouseXCurve" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SmoothMouseYCurve" /f >nul 2>&1
reg delete "HKLM\SYSTEM\CurrentControlSet\Services\mouclass\Parameters" /v "ThreadPriority" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Desktop" /v "ForegroundLockTimeout" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Desktop" /v "MenuShowDelay" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Desktop" /v "MouseWheelRouting" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Mouse" /v "Beep" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Mouse" /v "ExtendedSounds" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "ActiveWindowTracking" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "Beep" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "DoubleClickHeight" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "DoubleClickSpeed" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "DoubleClickWidth" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "ExtendedSounds" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseHoverHeight" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseHoverWidth" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseSensitivity" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseSpeed" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseThreshold1" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseThreshold2" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseTrails" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SmoothMouseXCurve" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SmoothMouseYCurve" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SnapToDefaultButton" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "SwapMouseButtons" /f >nul 2>&1
reg delete "HKCU\Control Panel\Mouse" /v "MouseHoverTime" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Sound" /v "Beep" /f >nul 2>&1
reg delete "HKU\.DEFAULT\Control Panel\Sound" /v "ExtendedSounds" /f >nul 2>&1
echo Done.
pause
