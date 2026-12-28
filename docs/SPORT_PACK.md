# Offline Sport pack

X Player can show a Sport page with no internet. Shops copy one JSON file and optional videos onto the phone over USB.

## Where to put the pack

Either path works:

- `Android/media/com.shammapps.xama/sport/sport-pack.json`
- `Download/Xama/Sport/sport-pack.json`

Highlight videos:

- `Android/media/com.shammapps.xama/sport/highlights/`
- `Download/Xama/Sport/Highlights/`

Short vertical reels:

- `Android/media/com.shammapps.xama/sport/reels/`
- `Download/Xama/Sport/Reels/`

If no shop pack is present, X Player shows the bundled sample pack and labels it as a sample.

## JSON format `xama-sport` version 1

```json
{
  "format": "xama-sport",
  "version": 1,
  "league": "Premier League",
  "fixtures": [
    {"id": "fx1", "league": "Premier League", "home": "Home FC", "away": "Away FC", "kickoff": "Sat 16:00", "score": "1 - 0", "status": "Full time"}
  ],
  "highlights": [
    {"title": "Home FC 1-0 Away FC", "file": "home-away.mp4", "league": "Premier League"}
  ],
  "reels": [
    {"title": "Goal of the week", "file": "goal.mp4"}
  ],
  "news": [
    {"title": "Headline", "body": "Short offline story.", "date": "2026-12-28"}
  ],
  "stats": [
    {"player": "Name", "team": "Home FC", "goals": 9, "assists": 4, "appearances": 12, "rating": 7.4}
  ],
  "table": [
    {"pos": 1, "team": "Home FC", "p": 12, "w": 8, "d": 3, "l": 1, "gd": 14, "pts": 27}
  ],
  "predictions": [
    {"id": "fx1", "home": "Home FC", "away": "Away FC", "kickoff": "Sat 16:00", "score": "", "status": "Pick a result"}
  ]
}
```

`file` is the video file name inside the highlights or reels folder.

Put a `league` name on every fixture, highlight, reel, news card, stat, table row, and prediction. The Sport page shows an **All** chip plus one chip for each league present in the pack. Supported names include Premier League, Champions League, La Liga, Serie A, Bundesliga, Ligue 1, CAF, and International. Any other league name in the pack also gets a chip.

Prediction picks stay on the phone only. They are not written back to the shop pack.
