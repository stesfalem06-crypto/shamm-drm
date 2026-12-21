# Shamm Watermark

Offline Windows app for **9 Multimedia and IT Solutions (Shamm Tesfalem)**.

It writes a hidden shop code into a **normal** movie file (MP4, MOV, MKV, WebM, AVI). The marked copy still opens in VLC, Windows Media Player, TVs and phones. Only this app, with the owner key, can read the shop name.

This app is independent of Xama / X Seller / `.shammvid`. It does not encrypt the movie.

## How to use

1. Start `ShammWatermark.exe`.
2. On first run a secret key is created. Open the **Key** tab and export a backup. Other PCs that must read codes need that same key file and password.
3. **Mark movies**
   - Add videos or a folder.
   - Type shop names (one per line) or import a `.txt` / `.csv` list.
   - Choose an output folder.
   - Click **Mark copies**.
   - Each shop gets `Output\ShopName\original-filename`.
4. **Read code**
   - Open one suspect video, or batch-read a folder.
   - The app shows the shop name, movie name and marking time, or **No code** / **Code damaged**.
   - Export the batch result to CSV.
5. The **Log** tab keeps a local record of which shop received which movie.

## What the mark survives

- Exact file copies
- Moving to a USB drive
- Transfer by cable

## What removes the mark

- Re-encoding (HandBrake, phone compressors, format converters)
- Remuxing / “saving as” in most editors and `ffmpeg -c copy`
- Cutting the file in a video editor

The mark is meant to find a shop copy that was handed on as the same file, not a re-encoded rip.

## Build

Windows, .NET 8:

```bat
dotnet publish src\Watermark.App\Watermark.App.csproj -c Release -r win-x64 --self-contained true -o publish\win-x64
dotnet publish src\Watermark.App\Watermark.App.csproj -c Release -r win-x86 --self-contained true -o publish\win-x86
```

GitHub Actions workflow: `.github/workflows/build-watermark.yml`.
