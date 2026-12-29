# X Sport Organizer

100% offline Windows desktop app for the content team that downloads normal football videos and prepares them for shops.

Shops receive the organized folders and transfer the files with X Seller. X Player 0.5.20 then shows each clip under **Sport → Highlights**, **Sport → Reels**, or **Sport → News**, filtered by league.

## Output contract

| Category | Filename tag | Folder |
|---|---|---|
| Highlights | `[SPORT-HL]` | `Sport\Highlights\<League>\` |
| Reels | `[SPORT-REEL]` | `Sport\Reels\<League>\` |
| News | `[SPORT-NEWS]` | `Sport\News\<League>\` |

League tags: `[PL]`, `[UCL]`, `[LALIGA]`, `[SERIEA]`, `[BUNDESLIGA]`, `[LIGUE1]`, `[CAF]`, `[INTL]`.

**General** writes no league tag and places the file directly in `Sport\<Category>\`.

Example:

```
Sport\Highlights\Premier League\[SPORT-HL] [PL] Arsenal vs Chelsea Extended Highlights.mp4
```

Re-tagging is idempotent: existing `[SPORT-...]` and league tags are stripped before the new tags are applied.

## Use

1. Run `XSportOrganizer.exe`.
2. Drop videos or folders onto the window, or click **Add Files** / **Add Folder**.
3. Select rows and press `1` Highlights, `2` Reels, `3` News. Use the league chips or `Alt+1`–`Alt+8` (`Alt+0` = General).
4. **Auto-Guess** fills category and league from the file name. Edit anything that looks wrong.
5. Choose **Copy** (default) or **Move**, pick an output root, then **Organize**.
6. **Undo Last Batch** reverses the last copy or move. **Check Sport Folder** inspects an existing `Sport\` tree and can retag / move misplaced files.

Settings, including the output root, are remembered in `%LocalAppData%\XSportOrganizer\settings.json`.

## Build

```
dotnet test XSportOrganizer.Tests
dotnet publish XSportOrganizer/XSportOrganizer.csproj -c Release -r win-x64 --self-contained true
dotnet publish XSportOrganizer/XSportOrganizer.csproj -c Release -r win-x86 --self-contained true
```

Developed by 9 Multimedia and IT Solutions (Shamm Tesfalem), 07162947
