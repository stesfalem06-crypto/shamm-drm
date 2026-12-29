# Temporary capture harness for the X Sport Organizer user manual.
# Launches the real published WPF exe, drives the UI, and saves genuine window captures.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NativeWin {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
    public const int SW_MAXIMIZE = 3;
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(int dwFlags, int dx, int dy, int dwData, int dwExtraInfo);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    public const byte VK_CONTROL = 0x11;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const int SW_RESTORE = 9;
    public const int MOUSEEVENTF_LEFTDOWN = 0x02;
    public const int MOUSEEVENTF_LEFTUP = 0x04;
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
}
"@

$Root = $env:CAPTURE_ROOT
if (-not $Root) { $Root = "D:\Sport Videos" }
if (-not (Test-Path "D:\")) {
    New-Item -ItemType Directory -Force -Path "C:\SportDisk" | Out-Null
    cmd /c "subst D: C:\SportDisk"
}
$OutDir = $env:CAPTURE_OUT
if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot "screenshots" }
$Exe = $env:CAPTURE_EXE
if (-not $Exe) { throw "CAPTURE_EXE is not set" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$Log = Join-Path $OutDir "capture-log.txt"
function Log([string]$m) {
    $line = "$(Get-Date -Format o) $m"
    Add-Content -Path $Log -Value $line
    Write-Host $line
}

function Wait-Until([scriptblock]$cond, [int]$seconds = 20, [string]$what = "condition") {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if (& $cond) { return }
        Start-Sleep -Milliseconds 250
    }
    throw "Timed out waiting for $what"
}

function Get-Desktop { [System.Windows.Automation.AutomationElement]::RootElement }

function Get-TopWindows {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Window)
    $top = @((Get-Desktop).FindAll([System.Windows.Automation.TreeScope]::Children, $cond))
    $nested = @((Get-Desktop).FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond))
    return @($top + $nested)
}

function Dump-Windows {
    foreach ($w in Get-TopWindows) {
        Log ("Window: " + $w.Current.Name)
    }
}

function Find-WindowByName([string]$name, [int]$seconds = 20) {
    $script:found = $null
    try {
        Wait-Until {
            $script:found = $null
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::NameProperty, $name)
            $exact = (Get-Desktop).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
            if ($exact) { $script:found = $exact; return $true }
            foreach ($w in Get-TopWindows) {
                $n = $w.Current.Name
                if ($n -eq $name -or $n -like "*$name*") {
                    $script:found = $w
                    return $true
                }
            }
            return $false
        } $seconds "window '$name'"
    } catch {
        Dump-Windows
        throw
    }
    return $script:found
}

function Find-Descendant($root, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $exact = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($exact) { return $exact }
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($el in $all) {
        $n = $el.Current.Name
        if ($n -and ($n -eq $name -or $n.StartsWith($name) -or $n -like "*$name*")) {
            return $el
        }
    }
    return $null
}

function Find-AllDescendants($root, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Click-Element($el) {
    if ($null -eq $el) { throw "Cannot click a missing element" }
    $hwnd = [IntPtr]::Zero
    try { $hwnd = [IntPtr]$el.Current.NativeWindowHandle } catch {}
    try {
        $pt = $el.GetClickablePoint()
        $x = [int]$pt.X
        $y = [int]$pt.Y
    } catch {
        $rect = $el.Current.BoundingRectangle
        $x = [int]($rect.X + $rect.Width / 2)
        $y = [int]($rect.Y + $rect.Height / 2)
    }
    Log ("Click at $x,$y on '" + $el.Current.Name + "'")
    [NativeWin]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 80
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0)
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTUP, 0, 0, 0, 0)
    Start-Sleep -Milliseconds 400
}

function Invoke-Element($el) {
    # Mouse click first. InvokePattern blocks when the button opens a modal dialog.
    Click-Element $el
}

function Get-Hwnd($el) {
    return [IntPtr]$el.Current.NativeWindowHandle
}

function Capture-Window($el, [string]$path, $highlights) {
    $hwnd = Get-Hwnd $el
    if ($hwnd -eq [IntPtr]::Zero) { throw "Window has no handle for $path" }
    [NativeWin]::ShowWindow($hwnd, [NativeWin]::SW_RESTORE) | Out-Null
    [NativeWin]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 400
    $rect = New-Object NativeWin+RECT
    [NativeWin]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
    $w = [Math]::Max(1, $rect.Right - $rect.Left)
    $h = [Math]::Max(1, $rect.Bottom - $rect.Top)
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    # Screen copy is more reliable than PrintWindow on this runner.
    $g.CopyFromScreen([Math]::Max(0, $rect.Left), [Math]::Max(0, $rect.Top), 0, 0, (New-Object System.Drawing.Size $w, $h))
    if ($highlights) {
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 255, 107, 44), 4)
        $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 107, 44))
        $font = New-Object System.Drawing.Font "Segoe UI", 12, ([System.Drawing.FontStyle]::Bold)
        $white = [System.Drawing.Brushes]::White
        $i = 1
        foreach ($item in $highlights) {
            $target = $item.Element
            if ($null -eq $target) { continue }
            $r = $target.Current.BoundingRectangle
            $x = [int]($r.X - $rect.Left) - 3
            $y = [int]($r.Y - $rect.Top) - 3
            $rw = [int]$r.Width + 6
            $rh = [int]$r.Height + 6
            $g.DrawRectangle($pen, $x, $y, $rw, $rh)
            $label = if ($item.Number) { [string]$item.Number } else { [string]$i }
            $cx = [Math]::Max(12, $x)
            $cy = [Math]::Max(12, $y)
            $g.FillEllipse($brush, $cx - 12, $cy - 12, 24, 24)
            $sf = New-Object System.Drawing.StringFormat
            $sf.Alignment = [System.Drawing.StringAlignment]::Center
            $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
            $g.DrawString($label, $font, $white, (New-Object System.Drawing.RectangleF ($cx-12), ($cy-12), 24, 24), $sf)
            $i++
        }
        $pen.Dispose(); $brush.Dispose(); $font.Dispose()
    }
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Log "Saved $path"
}

function Capture-NamedWindow([string]$name, [string]$file, $highlightNames) {
    $win = Find-WindowByName $name 15
    $marks = @()
    $n = 1
    foreach ($hn in $highlightNames) {
        $el = Find-Descendant $win $hn
        if ($el) { $marks += @{ Element = $el; Number = $n } }
        $n++
    }
    Capture-Window $win (Join-Path $OutDir $file) $marks
    return $win
}

function Find-ListRow($window, [string]$fileName) {
    $item = Find-Descendant $window $fileName
    if ($item) { return $item }
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::DataItem)))
    foreach ($row in $all) {
        if ($row.Current.Name -like "*$fileName*" -or (Find-Descendant $row $fileName)) {
            return $row
        }
    }
    return $null
}

function Select-ListItem($window, [string]$fileName) {
    $item = Find-ListRow $window $fileName
    if ($null -eq $item) { throw "Could not find list row $fileName" }
    Click-Element $item
}

function Add-ListItem($window, [string]$fileName) {
    $item = Find-ListRow $window $fileName
    if ($null -eq $item) { throw "Could not find list row $fileName" }
    # Ctrl+click adds the row to the current selection.
    $pt = $item.GetClickablePoint()
    [NativeWin]::SetCursorPos([int]$pt.X, [int]$pt.Y) | Out-Null
    [NativeWin]::keybd_event([NativeWin]::VK_CONTROL, 0, 0, [UIntPtr]::Zero)
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0)
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTUP, 0, 0, 0, 0)
    [NativeWin]::keybd_event([NativeWin]::VK_CONTROL, 0, [NativeWin]::KEYEVENTF_KEYUP, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 200
}

function Set-OutputPath($window, [string]$path) {
    $edit = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Edit)))
    if ($null -eq $edit) { throw "Output box not found" }
    $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $vp.SetValue($path)
}

function Handle-OpenFileDialog([string]$folder, [string[]]$files) {
    $dlg = $null
    try {
        Wait-Until {
            $script:dlgFound = $null
            foreach ($title in @("Add sport videos", "Open")) {
                $cond = New-Object System.Windows.Automation.PropertyCondition(
                    [System.Windows.Automation.AutomationElement]::NameProperty, $title)
                $script:dlgFound = (Get-Desktop).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
                if ($script:dlgFound) { return $true }
            }
            foreach ($w in Get-TopWindows) {
                $n = $w.Current.Name
                if ($n -like "*Add sport videos*" -or $n -eq "Open") {
                    $script:dlgFound = $w
                    return $true
                }
            }
            return $false
        } 15 "Add Files dialog"
    } catch {
        Dump-Windows
        throw
    }
    $dlg = $script:dlgFound
    Start-Sleep -Milliseconds 500
    Capture-Window $dlg (Join-Path $OutDir "05-add-files-dialog.png") @()

    $hwnd = Get-Hwnd $dlg
    if ($hwnd -ne [IntPtr]::Zero) { [NativeWin]::SetForegroundWindow($hwnd) | Out-Null }
    Start-Sleep -Milliseconds 200

    $quoted = ($files | ForEach-Object { '"' + (Join-Path $folder $_) + '"' }) -join ' '
    $edit = $null
    $edits = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Edit)))
    foreach ($e in $edits) {
        if ($e.Current.Name -like "*File name*" -or $e.Current.Name -eq "") { $edit = $e }
    }
    if (-not $edit -and $edits.Count -gt 0) { $edit = $edits.Item($edits.Count - 1) }
    if ($edit) { Click-Element $edit }
    [System.Windows.Forms.Clipboard]::SetText($quoted)
    [System.Windows.Forms.SendKeys]::SendWait("^a")
    [System.Windows.Forms.SendKeys]::SendWait("^v")
    Start-Sleep -Milliseconds 300
    $open = Find-Descendant $dlg "Open"
    if ($open) { Click-Element $open } else { [System.Windows.Forms.SendKeys]::SendWait("{ENTER}") }
}

function Handle-FolderDialog([string]$title, [string]$folder, [string]$shotName) {
    $dlg = Find-WindowByName $title 15
    Start-Sleep -Milliseconds 400
    if ($shotName) { Capture-Window $dlg (Join-Path $OutDir $shotName) @() }
    $hwnd = Get-Hwnd $dlg
    if ($hwnd -ne [IntPtr]::Zero) { [NativeWin]::SetForegroundWindow($hwnd) | Out-Null }
    [System.Windows.Forms.Clipboard]::SetText($folder)
    [System.Windows.Forms.SendKeys]::SendWait("%n")
    Start-Sleep -Milliseconds 150
    [System.Windows.Forms.SendKeys]::SendWait("^a")
    [System.Windows.Forms.SendKeys]::SendWait("^v")
    $select = Find-Descendant $dlg "Select Folder"
    if (-not $select) { $select = Find-Descendant $dlg "OK" }
    if ($select) { Click-Element $select } else { [System.Windows.Forms.SendKeys]::SendWait("{ENTER}") }
}

function Capture-Explorer([string]$folder, [string]$file) {
    Start-Process explorer.exe -ArgumentList $folder
    Start-Sleep -Seconds 2
    $name = Split-Path $folder -Leaf
    $win = $null
    try { $win = Find-WindowByName $name 10 } catch {
        # Explorer titles sometimes include the full path.
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Window)
        $wins = (Get-Desktop).FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
        foreach ($w in $wins) {
            if ($w.Current.Name -like "*$name*") { $win = $w; break }
        }
    }
    if ($null -eq $win) { throw "Explorer window for $folder not found" }
    $hwnd = Get-Hwnd $win
    [NativeWin]::MoveWindow($hwnd, 40, 40, 1100, 700, $true) | Out-Null
    Start-Sleep -Milliseconds 500
    Capture-Window $win (Join-Path $OutDir $file) @()
    [System.Windows.Forms.SendKeys]::SendWait("%{F4}")
    Start-Sleep -Milliseconds 400
}

# --- sample data ---
Log "Preparing sample folders under $Root"
$downloads = Join-Path $Root "Downloads"
$ready = Join-Path $Root "Ready For Shops"
$appDir = Join-Path $Root "XSportOrganizer"
New-Item -ItemType Directory -Force -Path $downloads, $ready, $appDir | Out-Null

$samples = @(
    @{ Name = "Arsenal vs Chelsea Extended Highlights.mp4"; Size = 48MB },
    @{ Name = "Liverpool vs Manchester City Goals.mp4"; Size = 36MB },
    @{ Name = "Real Madrid vs Barcelona Highlights.mp4"; Size = 42MB },
    @{ Name = "Vinicius skill reel.mp4"; Size = 8MB },
    @{ Name = "Salah shorts.mp4"; Size = 6MB },
    @{ Name = "Arteta press conference.mp4"; Size = 14MB },
    @{ Name = "Mbappe interview.mp4"; Size = 11MB },
    @{ Name = "Juventus vs Napoli Highlights.mp4"; Size = 33MB },
    @{ Name = "Bayern Munich goals.mp4"; Size = 29MB },
    @{ Name = "PSG vs Marseille Highlights.mp4"; Size = 31MB },
    @{ Name = "Al Ahly CAF final highlights.mp4"; Size = 27MB },
    @{ Name = "Brazil vs Argentina World Cup highlights.mp4"; Size = 39MB },
    @{ Name = "Champions League anthem reel.mp4"; Size = 7MB },
    @{ Name = "Training montage.mp4"; Size = 9MB }
)
foreach ($s in $samples) {
    $path = Join-Path $downloads $s.Name
    if (-not (Test-Path $path)) {
        $fs = [System.IO.File]::Create($path)
        $fs.SetLength([int64]$s.Size)
        $fs.Close()
    }
}

# Copy only the files that ship in the release zip.
Copy-Item $Exe (Join-Path $appDir "XSportOrganizer.exe") -Force
if ($env:CAPTURE_ZIPDIR) {
    foreach ($name in @("Install-XSportOrganizer.bat", "README.txt", "XSportOrganizer.exe")) {
        $src = Join-Path $env:CAPTURE_ZIPDIR $name
        if (Test-Path $src) { Copy-Item $src (Join-Path $appDir $name) -Force }
    }
}

Log "Capturing extracted zip folder"
Capture-Explorer $appDir "01-unzipped-folder.png"

Log "Starting $Exe"
$proc = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Seconds 4
if ($proc.HasExited) {
    throw "X Sport Organizer failed to open. Exit code $($proc.ExitCode)"
}
Log "App process started. PID $($proc.Id)"
$main = Find-WindowByName "X Sport Organizer" 25
$hwnd = Get-Hwnd $main
[NativeWin]::ShowWindow($hwnd, [NativeWin]::SW_RESTORE) | Out-Null
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$winW = [Math]::Max(980, $screen.Width - 8)
$winH = [Math]::Max(560, $screen.Height - 8)
[NativeWin]::MoveWindow($hwnd, 4, 4, $winW, $winH, $true) | Out-Null
Start-Sleep -Milliseconds 600
$main = Find-WindowByName "X Sport Organizer" 10

Log "Empty window"
Capture-Window $main (Join-Path $OutDir "02-main-empty.png") @(
    @{ Element = (Find-Descendant $main "Add Files"); Number = 1 },
    @{ Element = (Find-Descendant $main "Add Folder"); Number = 2 }
)

Log "Tour of main window"
Capture-Window $main (Join-Path $OutDir "03-main-tour.png") @(
    @{ Element = (Find-Descendant $main "Add Files"); Number = 1 },
    @{ Element = (Find-Descendant $main "Auto-Guess"); Number = 2 },
    @{ Element = (Find-Descendant $main "1  Highlights"); Number = 3 },
    @{ Element = (Find-Descendant $main "PL"); Number = 4 },
    @{ Element = (Find-Descendant $main "Browse"); Number = 5 },
    @{ Element = (Find-Descendant $main "Organize"); Number = 6 },
    @{ Element = (Find-Descendant $main "Check Sport Folder"); Number = 7 },
    @{ Element = (Find-Descendant $main "About"); Number = 8 }
)

Log "About window"
$aboutBtn = Find-Descendant $main "About"
if (-not $aboutBtn) { throw "About button not found" }
Invoke-Element $aboutBtn
Start-Sleep -Milliseconds 500
# If Invoke did not open the dialog, click the button with the mouse.
try {
    $about = Find-WindowByName "About X Sport Organizer" 4
} catch {
    $rect = $aboutBtn.Current.BoundingRectangle
    $x = [int]($rect.X + $rect.Width / 2)
    $y = [int]($rect.Y + $rect.Height / 2)
    [NativeWin]::SetCursorPos($x, $y) | Out-Null
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTDOWN, 0, 0, 0, 0)
    [NativeWin]::mouse_event([NativeWin]::MOUSEEVENTF_LEFTUP, 0, 0, 0, 0)
    $about = Find-WindowByName "About" 10
}
$closeBtn = $null
$buttons = $about.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)))
foreach ($b in $buttons) {
    if ($b.Current.Name -eq "Close") { $closeBtn = $b; break }
}
Capture-Window $about (Join-Path $OutDir "04-about.png") @(
    @{ Element = $closeBtn; Number = 1 }
)
Invoke-Element (Find-Descendant $about "Close")
Start-Sleep -Milliseconds 400
$main = Find-WindowByName "X Sport Organizer" 10

Log "Add Files"
Invoke-Element (Find-Descendant $main "Add Files")
Handle-OpenFileDialog $downloads @($samples.Name)
Start-Sleep -Seconds 1
$main = Find-WindowByName "X Sport Organizer" 10
# The File name box may accept only some long quoted paths. Add Folder loads the rest.
if (-not (Find-Descendant $main "Salah shorts.mp4")) {
    Log "Add Files did not load every sample; using Add Folder"
    try {
        $dlg = Find-WindowByName "Add sport videos" 2
        $cancel = Find-Descendant $dlg "Cancel"
        if ($cancel) { Click-Element $cancel }
    } catch {}
    Invoke-Element (Find-Descendant $main "Add Folder")
    Handle-FolderDialog "Add a folder of sport videos" $downloads "05b-add-folder-dialog.png"
    Start-Sleep -Seconds 1
    $main = Find-WindowByName "X Sport Organizer" 10
}
Wait-Until {
    $null -ne (Find-Descendant $main "Arsenal vs Chelsea Extended Highlights.mp4")
} 15 "files in the list"

Capture-Window $main (Join-Path $OutDir "06-files-added.png") @(
    @{ Element = (Find-Descendant $main "File Name"); Number = 1 },
    @{ Element = (Find-Descendant $main "Category"); Number = 2 },
    @{ Element = (Find-Descendant $main "League"); Number = 3 },
    @{ Element = (Find-Descendant $main "Preview Output Path"); Number = 4 }
)

Log "Select rows and assign category / league"
Select-ListItem $main "Vinicius skill reel.mp4"
if (Find-ListRow $main "Salah shorts.mp4") { Add-ListItem $main "Salah shorts.mp4" }
if (Find-ListRow $main "Champions League anthem reel.mp4") { Add-ListItem $main "Champions League anthem reel.mp4" }
Capture-Window $main (Join-Path $OutDir "07-rows-selected.png") @(
    @{ Element = (Find-Descendant $main "2  Reels"); Number = 1 }
)
Invoke-Element (Find-Descendant $main "2  Reels")
Start-Sleep -Milliseconds 400
Select-ListItem $main "Vinicius skill reel.mp4"
Invoke-Element (Find-Descendant $main "La Liga")
Start-Sleep -Milliseconds 300
if (Find-ListRow $main "Salah shorts.mp4") {
    Select-ListItem $main "Salah shorts.mp4"
    Invoke-Element (Find-Descendant $main "PL")
    Start-Sleep -Milliseconds 300
}
if (Find-ListRow $main "Champions League anthem reel.mp4") {
    Select-ListItem $main "Champions League anthem reel.mp4"
    Invoke-Element (Find-Descendant $main "UCL")
}
Start-Sleep -Milliseconds 400
Capture-Window $main (Join-Path $OutDir "08-category-league-assigned.png") @(
    @{ Element = (Find-Descendant $main "2  Reels"); Number = 1 },
    @{ Element = (Find-Descendant $main "La Liga"); Number = 2 }
)

Log "Auto-Guess"
Invoke-Element (Find-Descendant $main "Auto-Guess")
Start-Sleep -Milliseconds 500
Capture-Window $main (Join-Path $OutDir "09-auto-guess.png") @(
    @{ Element = (Find-Descendant $main "Auto-Guess"); Number = 1 }
)

Log "Fix a mistake"
Select-ListItem $main "Training montage.mp4"
Invoke-Element (Find-Descendant $main "3  News")
Start-Sleep -Milliseconds 200
Invoke-Element (Find-Descendant $main "General")
Start-Sleep -Milliseconds 400
Capture-Window $main (Join-Path $OutDir "10-fix-mistake.png") @(
    @{ Element = (Find-Descendant $main "3  News"); Number = 1 },
    @{ Element = (Find-Descendant $main "General"); Number = 2 }
)

Log "Output folder"
Set-OutputPath $main $ready
Start-Sleep -Milliseconds 300
Capture-Window $main (Join-Path $OutDir "11-output-folder.png") @(
    @{ Element = (Find-Descendant $main "Browse"); Number = 1 }
)

Log "Copy vs Move"
$copy = Find-Descendant $main "Copy"
Capture-Window $main (Join-Path $OutDir "12-copy-move.png") @(
    @{ Element = $copy; Number = 1 },
    @{ Element = (Find-Descendant $main "Move"); Number = 2 }
)

Log "Organize"
Invoke-Element (Find-Descendant $main "Organize")
Wait-Until {
    $label = Find-Descendant $main "Done."
    $statusTexts = $main.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text)))
    foreach ($t in $statusTexts) {
        if ($t.Current.Name -like "Done.*") { return $true }
    }
    return $false
} 30 "organize finished"
Start-Sleep -Milliseconds 400
Capture-Window $main (Join-Path $OutDir "13-organize-done.png") @(
    @{ Element = (Find-Descendant $main "Organize"); Number = 1 },
    @{ Element = (Find-Descendant $main "Undo Last Batch"); Number = 2 },
    @{ Element = (Find-Descendant $main "Open Output Folder"); Number = 3 }
)

Log "Output folders in Explorer"
$sport = Join-Path $ready "Sport"
if (-not (Test-Path $sport)) { throw "Sport output folder was not created: $sport" }
Capture-Explorer $sport "14-sport-folder.png"
$hl = Join-Path $sport "Highlights\Premier League"
if (Test-Path $hl) { Capture-Explorer $hl "15-highlights-pl.png" }

Log "Undo"
$main = Find-WindowByName "X Sport Organizer" 10
Invoke-Element (Find-Descendant $main "Undo Last Batch")
Start-Sleep -Seconds 1
Capture-Window $main (Join-Path $OutDir "16-undo.png") @(
    @{ Element = (Find-Descendant $main "Undo Last Batch"); Number = 1 }
)

Log "Organize again for check/clean"
# Files are still in the list after Copy. Organize again.
Invoke-Element (Find-Descendant $main "Organize")
Wait-Until {
    $statusTexts = $main.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text)))
    foreach ($t in $statusTexts) {
        if ($t.Current.Name -like "Done.*") { return $true }
    }
    return $false
} 30 "second organize finished"

# Plant a messy file so Check Sport Folder has something to clean.
$messyDir = Join-Path $sport "Highlights"
New-Item -ItemType Directory -Force -Path $messyDir | Out-Null
$messy = Join-Path $messyDir "Chelsea vs Arsenal.mp4"
$fs = [System.IO.File]::Create($messy)
$fs.SetLength(12MB)
$fs.Close()

Log "Check Sport Folder"
Invoke-Element (Find-Descendant $main "Check Sport Folder")
Handle-FolderDialog "Choose the Sport folder or its parent output root" $ready "17-check-folder-dialog.png"
Start-Sleep -Seconds 1
$main = Find-WindowByName "X Sport Organizer" 10
Capture-Window $main (Join-Path $OutDir "18-check-sport.png") @(
    @{ Element = (Find-Descendant $main "Clean / Retag Folder"); Number = 1 },
    @{ Element = (Find-Descendant $main "Rescan"); Number = 2 },
    @{ Element = (Find-Descendant $main "Back to Organize"); Number = 3 }
)

Log "Clean / Retag Folder"
Invoke-Element (Find-Descendant $main "Clean / Retag Folder")
Start-Sleep -Seconds 2
$main = Find-WindowByName "X Sport Organizer" 10
Capture-Window $main (Join-Path $OutDir "19-clean-sport.png") @(
    @{ Element = (Find-Descendant $main "Clean / Retag Folder"); Number = 1 }
)

Log "Closing app"
$main = Find-WindowByName "X Sport Organizer" 10
$hwnd = Get-Hwnd $main
[NativeWin]::SetForegroundWindow($hwnd) | Out-Null
[System.Windows.Forms.SendKeys]::SendWait("%{F4}")
Start-Sleep -Seconds 1
if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null }
Log "Capture complete"
