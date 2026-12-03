@echo off
title Re-enable All Telemetry Scheduled Tasks
net session >nul 2>&1
if %errorLevel% neq 0 ( echo Please run as Administrator! & pause & exit /b 1 )
for %%s in (
    "Microsoft\Windows\Application Experience\AitAgent"
    "Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser"
    "Microsoft\Windows\Application Experience\ProgramDataUpdater"
    "Microsoft\Windows\Customer Experience Improvement Program\Consolidator"
    "Microsoft\Windows\Customer Experience Improvement Program\KernelCeipTask"
    "Microsoft\Windows\Customer Experience Improvement Program\Uploader"
    "Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector"
    "Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload"
    "Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioUpload"
    "Microsoft\Windows\Location\Notifications"
    "Microsoft\Windows\PI\Sqm-Tasks"
    "Microsoft\Windows\Power Efficiency Diagnostics\AnalyzeSystem"
    "Microsoft\Windows\Windows Error Reporting\QueueReporting"
    "Microsoft\Windows\WindowsUpdate\Automatic App Update"
    "Microsoft\Office\OfficeTelemetryAgentLogOn"
    "Microsoft\Office\OfficeTelemetryAgentFallBack"
    "Microsoft\Windows\CloudExperienceHost\CreateObjectTask"
) do (
    schtasks /Change /TN "%%s" /Enable >nul 2>&1
)
echo Done.
pause
