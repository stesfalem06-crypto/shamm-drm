# Install X Seller x64 and x86, launch each installed exe, and require a visible main window.
# Diagnostics go to -OutDir (CI uses RUNNER_TEMP), never into the shipped publish folder.
param(
  [Parameter(Mandatory=$true)][string]$X64Setup,
  [Parameter(Mandatory=$true)][string]$X86Setup,
  [string]$OutDir = ""
)
$ErrorActionPreference = "Stop"
if (-not $OutDir) { $OutDir = Join-Path $env:TEMP "xseller-smoke" }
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
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int w, int h, bool repaint);
  public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@

function Write-Smoke([string]$msg) {
  $line = (Get-Date -Format "HH:mm:ss") + "  " + $msg
  Write-Host $line
  Add-Content -Path (Join-Path $OutDir "smoke.log") -Value $line
}

function Get-AppWindows([int]$processId) {
  $found = New-Object System.Collections.Generic.List[object]
  $cb = [SmokeWin+EnumProc]{
    param($h, $l)
    $wpid = 0
    [void][SmokeWin]::GetWindowThreadProcessId($h, [ref]$wpid)
    if ($wpid -eq $processId -and [SmokeWin]::IsWindowVisible($h)) {
      $sb = New-Object System.Text.StringBuilder 512
      [void][SmokeWin]::GetWindowText($h, $sb, $sb.Capacity)
      $title = $sb.ToString()
      if ($title) { $found.Add([pscustomobject]@{ Handle = $h; Title = $title }) }
    }
    return $true
  }
  [void][SmokeWin]::EnumWindows($cb, [IntPtr]::Zero)
  return $found
}

function Save-Screenshot([string]$path, $window) {
  try {
    if ($window -and $window.Handle -ne [IntPtr]::Zero) {
      $rect = New-Object SmokeWin+RECT
      if ([SmokeWin]::GetWindowRect($window.Handle, [ref]$rect)) {
        $w = [Math]::Max(1, $rect.Right - $rect.Left)
        $h = [Math]::Max(1, $rect.Bottom - $rect.Top)
        $bmp = New-Object System.Drawing.Bitmap $w, $h
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $hdc = $g.GetHdc()
        [void][SmokeWin]::PrintWindow($window.Handle, $hdc, 2)
        $g.ReleaseHdc($hdc)
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose(); $bmp.Dispose()
        # PrintWindow often returns a blank WPF client area. Fall back to a screen crop.
        $check = [System.Drawing.Bitmap]::FromFile($path)
        $blank = $true
        foreach ($pt in @(@(40, 80), @(200, 160), @(400, 240))) {
          $x = [Math]::Min($pt[0], $check.Width - 1)
          $y = [Math]::Min($pt[1], $check.Height - 1)
          $sample = $check.GetPixel($x, $y)
          if ($sample.R -lt 250 -or $sample.G -lt 250 -or $sample.B -lt 250) { $blank = $false; break }
        }
        $check.Dispose()
        if (-not $blank) { return }
      }
    }
  } catch {
    Write-Smoke "PrintWindow screenshot failed: $($_.Exception.Message)"
  }
  if ($window -and $window.Handle -ne [IntPtr]::Zero) {
    $rect = New-Object SmokeWin+RECT
    if ([SmokeWin]::GetWindowRect($window.Handle, [ref]$rect)) {
      $w = [Math]::Max(1, $rect.Right - $rect.Left)
      $h = [Math]::Max(1, $rect.Bottom - $rect.Top)
      $bmp = New-Object System.Drawing.Bitmap $w, $h
      $g = [System.Drawing.Graphics]::FromImage($bmp)
      $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size $w, $h))
      $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
      $g.Dispose(); $bmp.Dispose()
      return
    }
  }
  $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
  $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
}

function Stop-Named([string[]]$names) {
  foreach ($name in $names) {
    Get-Process -Name $name -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  }
}

function Stop-XSeller {
  Stop-Named @("XSeller")
  Start-Sleep -Seconds 1
}

function Wait-ProcessOnly([System.Diagnostics.Process]$proc, [int]$timeoutSec, [string]$label) {
  # Wait only for this PID. Do not use Start-Process -Wait: Windows PowerShell 5.1
  # waits for the whole process tree, including installer children such as the app,
  # driver setup, or adb.
  $exited = $proc.WaitForExit($timeoutSec * 1000)
  if (-not $exited) {
    Write-Smoke "$label timed out after ${timeoutSec}s (pid $($proc.Id)); stopping that process only"
    try { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue } catch { }
    throw "$label timed out after ${timeoutSec}s"
  }
  # Refresh exit code after WaitForExit.
  $proc.Refresh()
  return $proc.ExitCode
}

function Install-Setup([string]$setup, [string]$arch) {
  if (!(Test-Path $setup)) { throw "Missing installer: $setup" }
  Write-Smoke "Installing $arch from $setup"
  $p = Start-Process -FilePath $setup -ArgumentList "/VERYSILENT","/SUPPRESSMSGBOXES","/NORESTART","/SP-" -PassThru
  $code = Wait-ProcessOnly $p 120 "$arch installer"
  Write-Smoke "$arch installer exit $code"
  if ($code -ne 0) { throw "$arch installer failed with $code" }
  # Driver setup is not part of the launch check. Stop leftovers so they cannot linger.
  Stop-Named @("msiexec", "pnputil")
}

function Collect-Diagnostics([string]$arch) {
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
    $events = Get-WinEvent -FilterHashtable @{ LogName = "Application"; StartTime = (Get-Date).AddMinutes(-8) } -MaxEvents 40 -ErrorAction Stop
    $events | Where-Object { $_.Message -match "XSeller" } | Select-Object -First 8 | ForEach-Object {
      $text = ($_.Message -replace "\s+", " ")
      if ($text.Length -gt 400) { $text = $text.Substring(0, 400) }
      Write-Smoke ("EVENT " + $_.TimeCreated + " " + $_.Id + " " + $text)
    }
  } catch { Write-Smoke "Event log read failed: $($_.Exception.Message)" }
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
  $windows = @()
  while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    if ($proc.HasExited) { break }
    $windows = @(Get-AppWindows $proc.Id)
    if ($windows | Where-Object { $_.Title -eq "X Seller" }) { break }
  }
  $alive = -not $proc.HasExited
  $main = $windows | Where-Object { $_.Title -eq "X Seller" } | Select-Object -First 1
  $titles = @($windows | ForEach-Object { $_.Title })
  $shot = Join-Path $OutDir ("window-" + $arch + ".png")
  Collect-Diagnostics $arch

  $exitCode = $null
  if ($proc.HasExited) { $exitCode = $proc.ExitCode }
  Write-Smoke "$arch alive=$alive exit=$exitCode titles=$($titles -join ' | ')"
  if (-not $alive) { throw "$arch X Seller exited before the main window stayed up. Exit=$exitCode" }
  if (-not $main) { throw "$arch X Seller process is running but no visible 'X Seller' window. Titles: $($titles -join ' | ')" }
  # Give WPF time to paint before the screenshot. An immediate PrintWindow can be blank.
  Start-Sleep -Seconds 4
  $windows = @(Get-AppWindows $proc.Id)
  $main = $windows | Where-Object { $_.Title -eq "X Seller" } | Select-Object -First 1
  try { Save-Screenshot $shot $main } catch { Write-Smoke "Screenshot failed: $($_.Exception.Message)" }

  # Exercise search, menus, and the dashboard. A crash here fails the smoke test.
  try {
    [void][SmokeWin]::ShowWindow($main.Handle, 9)
    [void][SmokeWin]::SetForegroundWindow($main.Handle)
    # 1024x768-class capture: keep the whole window on the primary screen.
    [void][SmokeWin]::MoveWindow($main.Handle, 0, 0, 1024, 768, $true)
    Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait("smoke")
    Start-Sleep -Milliseconds 600
    [System.Windows.Forms.SendKeys]::SendWait("{F8}")
    Start-Sleep -Seconds 1
    # Keep the window on screen so the dashboard capture is not cropped.
    [void][SmokeWin]::ShowWindow($main.Handle, 9)
    $windowsDash = @(Get-AppWindows $proc.Id)
    $mainDash = $windowsDash | Where-Object { $_.Title -eq "X Seller" } | Select-Object -First 1
    $dashShot = Join-Path $OutDir ("dashboard-" + $arch + ".png")
    try { Save-Screenshot $dashShot $mainDash } catch { Write-Smoke "Dashboard screenshot failed: $($_.Exception.Message)" }
    foreach ($menu in @("%f", "%e", "%v", "%s", "%b", "%t", "%h")) {
      [System.Windows.Forms.SendKeys]::SendWait($menu)
      Start-Sleep -Milliseconds 200
      [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
    }
    foreach ($sort in @("^1", "^2", "^3", "^5", "^6")) {
      [System.Windows.Forms.SendKeys]::SendWait($sort)
      Start-Sleep -Milliseconds 200
    }
    [System.Windows.Forms.SendKeys]::SendWait("%s")
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("v")
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("+{F10}")
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}")
    [System.Windows.Forms.SendKeys]::SendWait("{F8}")
    Start-Sleep -Milliseconds 400
    $timing = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "XSeller\search-timing.txt"
    if (Test-Path $timing) { Copy-Item $timing (Join-Path $OutDir ("search-timing-" + $arch + ".txt")) -Force }
    $roots = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "XSeller\library-roots.json"
    if (Test-Path $roots) { Copy-Item $roots (Join-Path $OutDir ("library-roots-" + $arch + ".json")) -Force }
    if ($proc.HasExited) { throw "$arch exited while menus were exercised." }
    Write-Smoke "$arch exercised menus, sorts, filter, context menu, and dashboard"
  } catch {
    Write-Smoke "$arch UI exercise error: $($_.Exception.Message)"
    throw
  }

  Start-Sleep -Seconds 2
  if ($proc.HasExited) { throw "$arch X Seller window appeared and then the process exited." }
  $windows2 = @(Get-AppWindows $proc.Id)
  if (-not ($windows2 | Where-Object { $_.Title -eq "X Seller" })) { throw "$arch X Seller window disappeared." }
  Write-Smoke "$arch main window stayed up"
  Stop-XSeller

  # Restart with the data the first launch left behind.
  $proc2 = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
  $deadline2 = (Get-Date).AddSeconds(25)
  $again = $null
  while ((Get-Date) -lt $deadline2) {
    Start-Sleep -Milliseconds 500
    if ($proc2.HasExited) { break }
    $again = @(Get-AppWindows $proc2.Id) | Where-Object { $_.Title -eq "X Seller" } | Select-Object -First 1
    if ($again) { break }
  }
  if ($proc2.HasExited -or -not $again) { throw "$arch did not reopen with existing shop data." }
  Write-Smoke "$arch restarted with existing data"
  Stop-XSeller
}

# Leftover shop data from an earlier install must not be deleted, and must not block launch.
$docs = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "XSeller"
New-Item -ItemType Directory -Force -Path $docs | Out-Null
$marker = Join-Path $docs "smoke-keep.txt"
if (!(Test-Path $marker)) { Set-Content -Path $marker -Value "keep-shop-data" }
$rootsFile = Join-Path $docs "library-roots.json"
if (!(Test-Path $rootsFile)) {
  Set-Content -Path $rootsFile -Value '{"Version":2,"Roots":["C:\\Users\\runneradmin\\Documents"],"ScanEverything":false}'
}
$settings = Join-Path $docs "ui-settings.json"
if (!(Test-Path $settings)) {
  Set-Content -Path $settings -Value '{"Version":1,"DashboardOpen":false,"FiltersVisible":true,"StatusBarVisible":true,"Filter":"Everything"}'
}

try {
  Write-Smoke "Search benchmark on a 500,000-item index"
  $benchOut = Join-Path $OutDir "search-bench.txt"
  dotnet run -c Release --project (Join-Path $PSScriptRoot "search-bench\search-bench.csproj") | Tee-Object -FilePath $benchOut
  if ($LASTEXITCODE -ne 0) { throw "Search benchmark failed." }

  Write-Smoke "Explorer paste probe"
  dotnet run -c Release --project (Join-Path $PSScriptRoot "paste-probe\paste-probe.csproj") -- $OutDir
  if ($LASTEXITCODE -ne 0) { throw "Paste probe failed with exit $LASTEXITCODE." }
  if (Test-Path (Join-Path $OutDir "paste-probe.log")) {
    Get-Content (Join-Path $OutDir "paste-probe.log") | ForEach-Object { Write-Smoke $_ }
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
  exit 0
} catch {
  Write-Smoke ("SMOKE FAIL: " + $_.Exception.Message)
  try { Collect-Diagnostics "fail" } catch { }
  Stop-XSeller
  exit 1
}
