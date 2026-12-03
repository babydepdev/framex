@echo off
title Revert Remove Windows Start Menu
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Reverting Start Menu Removal...
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Deprovisioned" /v Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Deprovisioned" /v Microsoft.Windows.Search_cw5n1h2txyewy /f >nul 2>&1
sc config WSearch start= demand >nul 2>&1
schtasks /change /tn "\Microsoft\Windows\Shell\FamilySafetyMonitor" /enable >nul 2>&1
schtasks /change /tn "\Microsoft\Windows\Shell\FamilySafetyRefresh" /enable >nul 2>&1
schtasks /change /tn "\Microsoft\Windows\Shell\FamilySafetyUpload" /enable >nul 2>&1
schtasks /change /tn "\Microsoft\Windows\Search\SearchIndexer" /enable >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" /v Start_ShowClassicMode /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Search" /v SearchboxTaskbarMode /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Search" /v BingSearchEnabled /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Search" /v CortanaConsent /f >nul 2>&1
echo Done.
pause
