@echo off
title Revert Telemetry Hosts Block
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
echo Removing telemetry domain blocks from hosts file...
set hosts=%SystemRoot%\System32\drivers\etc\hosts
set domains=vortex.data.microsoft.com vortex-win.data.microsoft.com telecommand.telemetry.microsoft.com telecommand.telemetry.microsoft.com.nsatc.net ocs.spynet.com sqm.telemetry.microsoft.com sqm.telemetry.microsoft.com.nsatc.net watson.telemetry.microsoft.com watson.telemetry.microsoft.com.nsatc.net redir.metaservices.microsoft.com choice.microsoft.com choice.microsoft.com.nsatc.net df.telemetry.microsoft.com reports.wes.df.telemetry.microsoft.com wes.df.telemetry.microsoft.com services.wes.df.telemetry.microsoft.com sqm.df.telemetry.microsoft.com telephony.jam.trafficmanager.net rad.msn.com win10.ipv6.microsoft.com ie.telemetry.microsoft.com ie.telemetry.microsoft.com.nsatc.net settings-sandbox.data.microsoft.com settings-win.data.microsoft.com watson.ppe.telemetry.microsoft.com telemetry.appex.bing.net telemetry.urs.microsoft.com telemetry.verizon.com data-store.cloud.microsoft.com data.microsoft.com ssw.live.com watson.microsoft.com
for %%i in (%domains%) do (
    find "%%i" "%hosts%" >nul 2>&1
    if errorlevel 0 (
        type "%hosts%" | findstr /v "%%i" > "%temp%\hosts.tmp"
        copy /y "%temp%\hosts.tmp" "%hosts%" >nul 2>&1
    )
)
echo Done. Telemetry domains unblocked.
ipconfig /flushdns >nul 2>&1
pause
