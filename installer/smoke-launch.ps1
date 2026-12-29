# Install X Seller x64 and x86, launch each installed exe, and require a visible main window.
# Writes screenshots and logs under publish\smoke (or -OutDir).
param(
  [Parameter(Mandatory=$true)][string]$X64Setup,
  [Parameter(Mandatory=$true)][string]$X86Setup,
  [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
if (-not $OutDir) { $OutDir = Join-Path (Get-Location) "smoke" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class SmokeWin {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
}
"@

function Write-Smoke([string]$msg) {
  $line = (Get-Date -Format "HH:mm:ss") + "  " + $msg
  Write-Host $line
  Add-Content -Path (Join-Path $OutDir "smoke.log") -Value $line
}

function Get-AppWindows([int]$processId) {
  $found = New-Object System.Collections.Generic.List[string]
  $cb = [SmokeWin+EnumProc]{
    param($h, $l)
    $pid = 0
    [void][SmokeWin]::GetWindowThreadProcessId($h, [ref]$pid)
    if ($pid -eq $processId -and [SmokeWin]::IsWindowVisible($h)) {
      $sb = New-Object System.Text.StringBuilder 512
      [void][SmokeWin]::GetWindowText($h, $sb, $sb.Capacity)
      $title = $sb.ToString()
      if ($title) { $found.Add($title) }
    }
    return $true
  }
  [void][SmokeWin]::EnumWindows($cb, [IntPtr]::Zero)
  return $found
}

function Save-Screenshot([string]$path) {
  $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
}

function Stop-XSeller {
  Get-Process -Name "XSeller" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  Start-Sleep -Seconds 1
}

function Install-Setup([string]$setup, [string]$arch) {
  if (!(Test-Path $setup)) { throw "Missing installer: $setup" }
  Write-Smoke "Installing $arch from $setup"
  $p = Start-Process -FilePath $setup -ArgumentList "/VERYSILENT","/SUPPRESSMSGBOXES","/NORESTART","/SP-" -Wait -PassThru
  Write-Smoke "$arch installer exit $($p.ExitCode)"
  if ($p.ExitCode -ne 0) { throw "$arch installer failed with $($p.ExitCode)" }
}

function Launch-And-Check([string]$arch) {
  $exe = Join-Path $env:LOCALAPPDATA "XSeller\XSeller.exe"
  $dll = Join-Path $env:LOCALAPPDATA "XSeller\shamm_crypto.dll"
  if (!(Test-Path $exe)) { throw "$arch installed exe missing: $exe" }
  if (!(Test-Path $dll)) { throw "$arch shamm_crypto.dll missing next to installed exe" }
  Write-Smoke "Launching $arch $exe"
  $env:XSELLER_SMOKE = "1"
  $proc = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
  $deadline = (Get-Date).AddSeconds(25)
  $titles = @()
  while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    if ($proc.HasExited) { break }
    $titles = @(Get-AppWindows $proc.Id)
    if ($titles | Where-Object { $_ -like "*X Seller*" }) { break }
  }
  $alive = -not $proc.HasExited
  $shot = Join-Path $OutDir ("window-" + $arch + ".png")
  try { Save-Screenshot $shot } catch { Write-Smoke "Screenshot failed: $($_.Exception.Message)" }
  $logCandidates = @(
    (Join-Path ([Environment]::GetFolderPath("MyDocuments")) "XSeller\startup.log"),
    (Join-Path $env:TEMP "xseller-startup.log")
  )
  foreach ($log in $logCandidates) {
    if (Test-Path $log) {
      Write-Smoke "---- $log ----"
      Get-Content $log | ForEach-Object { Write-Smoke $_ }
      Copy-Item $log (Join-Path $OutDir ("startup-" + $arch + ".log")) -Force
    }
  }
  try {
    Get-WinEvent -FilterHashtable @{ LogName = "Application"; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction SilentlyContinue |
      Where-Object { $_.Message -match "XSeller" } |
      Select-Object -First 8 |
      ForEach-Object { Write-Smoke ("EVENT " + $_.TimeCreated + " " + $_.Id + " " + ($_.Message -replace "\s+", " ").Substring(0, [Math]::Min(400, ($_.Message -replace "\s+", " ").Length))) }
  } catch { Write-Smoke "Event log read failed: $($_.Exception.Message)" }

  Write-Smoke "$arch alive=$alive exit=$($proc.ExitCode) titles=$($titles -join ' | ')"
  if (-not $alive) { throw "$arch X Seller exited before the main window stayed up. Exit=$($proc.ExitCode)" }
  if (-not ($titles | Where-Object { $_ -like "*X Seller*" })) { throw "$arch X Seller process is running but no visible 'X Seller' window. Titles: $($titles -join ' | ')" }
  Start-Sleep -Seconds 3
  if ($proc.HasExited) { throw "$arch X Seller window appeared and then the process exited." }
  $titles2 = @(Get-AppWindows $proc.Id)
  if (-not ($titles2 | Where-Object { $_ -like "*X Seller*" })) { throw "$arch X Seller window disappeared." }
  Write-Smoke "$arch main window stayed up"
  Stop-XSeller
}

# Leftover shop data from an earlier install must not be deleted, and must not block launch.
$docs = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "XSeller"
New-Item -ItemType Directory -Force -Path $docs | Out-Null
$marker = Join-Path $docs "smoke-keep.txt"
if (!(Test-Path $marker)) { Set-Content -Path $marker -Value "keep-shop-data" }
$settings = Join-Path $docs "ui-settings.json"
if (!(Test-Path $settings)) {
  Set-Content -Path $settings -Value '{"Version":1,"DashboardOpen":false,"FiltersVisible":true,"StatusBarVisible":true,"Filter":"Everything"}'
}

Stop-XSeller
Install-Setup $X64Setup "x64"
Launch-And-Check "x64"
if (!(Test-Path $marker)) { throw "Smoke marker in Documents\XSeller was deleted." }

Stop-XSeller
Install-Setup $X86Setup "x86"
Launch-And-Check "x86"
if (!(Test-Path $marker)) { throw "Smoke marker in Documents\XSeller was deleted after x86 install." }

Write-Smoke "SMOKE PASS"
