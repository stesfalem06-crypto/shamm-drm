@echo off
title Shamm Watermark - Install
set "DEST=%LOCALAPPDATA%\ShammWatermark"
mkdir "%DEST%" 2>nul
xcopy /E /I /Y "%~dp0*" "%DEST%" >nul
powershell -NoProfile -Command ^
  "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\Shamm Watermark.lnk'); ^
   $s.TargetPath='%DEST%\ShammWatermark.exe'; $s.WorkingDirectory='%DEST%'; $s.Save()"
set "SM=%APPDATA%\Microsoft\Windows\Start Menu\Programs"
powershell -NoProfile -Command ^
  "$s=(New-Object -ComObject WScript.Shell).CreateShortcut('%SM%\Shamm Watermark.lnk'); ^
   $s.TargetPath='%DEST%\ShammWatermark.exe'; $s.WorkingDirectory='%DEST%'; $s.Save()"
echo Done. Launching Shamm Watermark...
start "" "%DEST%\ShammWatermark.exe"
