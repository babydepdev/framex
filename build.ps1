<#
  สร้าง FrameX (C# / WPF / .NET Framework 4.8)
  ใช้:  powershell -ExecutionPolicy Bypass -File build.ps1
  ต้องมี .NET SDK 8 ขึ้นไป (winget install Microsoft.DotNet.SDK.8)
  ผลลัพธ์: dist\FrameX-Setup.exe  (ไฟล์เดียว: ติดตั้ง / เปิดโปรแกรม / ถอนการติดตั้ง)
           + dist\FRAME-X-Setup.exe สำเนาชื่อเดิมให้ตัวอัปเดตของเวอร์ชัน 2.0.0
#>
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
if (-not (Test-Path -LiteralPath $dotnet)) { throw 'ไม่พบ .NET SDK — ติดตั้งด้วย: winget install Microsoft.DotNet.SDK.8' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
$proj = Join-Path $root 'src\FrameX\FrameX.csproj'
& $dotnet build $proj -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "build ล้มเหลว (exit $LASTEXITCODE)" }
$exe = Join-Path $root 'src\FrameX\bin\Release\net48\5M Optimizer.exe'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$out = Join-Path $dist 'FrameX-Setup.exe'
Copy-Item -LiteralPath $exe -Destination $out -Force

# ---- code signing (ทำเมื่อมีใบรับรอง — ไม่มีก็ข้าม) ----
#  วิธี 1: $env:FMO_SIGN_PFX = 'C:\path\cert.pfx' และ $env:FMO_SIGN_PASS = 'รหัส'
#  วิธี 2: $env:FMO_SIGN_THUMB = '<thumbprint>' ของใบรับรองใน Cert:\CurrentUser\My (เช่น token USB ของ EV cert)
if ($env:FMO_SIGN_PFX -or $env:FMO_SIGN_THUMB) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $signtool) { throw 'ไม่พบ signtool.exe — ติดตั้ง Windows SDK (winget install Microsoft.WindowsSDK.10.0.22621)' }
    $sargs = @('sign', '/fd', 'sha256', '/tr', 'http://timestamp.digicert.com', '/td', 'sha256', '/d', 'FrameX')
    if ($env:FMO_SIGN_PFX) { $sargs += @('/f', $env:FMO_SIGN_PFX); if ($env:FMO_SIGN_PASS) { $sargs += @('/p', $env:FMO_SIGN_PASS) } }
    else { $sargs += @('/sha1', $env:FMO_SIGN_THUMB) }
    & $signtool.FullName @sargs $out
    if ($LASTEXITCODE -ne 0) { throw "ลงนามไฟล์ไม่สำเร็จ (exit $LASTEXITCODE)" }
    & $signtool.FullName verify /pa $out | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'ตรวจลายเซ็นหลังลงนามไม่ผ่าน' }
    Write-Host 'ลงนามดิจิทัลแล้ว' -ForegroundColor Green
} else { Write-Host 'ไม่ได้ลงนามดิจิทัล (ตั้ง FMO_SIGN_PFX หรือ FMO_SIGN_THUMB เพื่อลงนาม)' -ForegroundColor DarkGray }
# self-test regex ของการตรวจเครื่อง
& $out -selftest | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'selftest ล้มเหลว' }
$h = (Get-FileHash -LiteralPath $out -Algorithm SHA256).Hash
Write-Host "สร้างแล้ว: $out" -ForegroundColor Green
Write-Host "SHA256: $h"
# ไฟล์ hash สำหรับแนบใน GitHub Release (ตัวอัปเดตในโปรแกรมใช้ตรวจไฟล์ที่ดาวน์โหลด)
Set-Content -LiteralPath ($out + '.sha256') -Value "$h  FrameX-Setup.exe" -Encoding ASCII
# สำเนาชื่อเดิม: ตัวอัปเดตของเวอร์ชัน 2.0.0 หาเฉพาะ FRAME-X-Setup.exe — แนบทั้ง 4 ไฟล์ใน release จนกว่าผู้ใช้จะอัปเดตกันหมด
$legacy = Join-Path $dist 'FRAME-X-Setup.exe'
Copy-Item -LiteralPath $out -Destination $legacy -Force
Set-Content -LiteralPath ($legacy + '.sha256') -Value "$h  FRAME-X-Setup.exe" -Encoding ASCII