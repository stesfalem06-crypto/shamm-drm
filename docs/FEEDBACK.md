# Ratings and comments (offline)

Viewers rate movies and write comments in Xama. The data stays on the phone next to the videos. When the phone is plugged into a shop PC, X Seller copies it into the shop database. Shops export a JSON file on USB. Shamm Master compiles those files and writes a producer feedback file.

DRM / crypto is unchanged. Nothing in this flow needs the internet.

## 1. Phone file (Xama)

Xama writes the same JSON to every MTP-visible place X Seller checks:

1. `Android/media/com.shammapps.xama/xama-feedback.json`
2. `Download/Xama/xama-feedback.json`
3. `Download/Xama/.xama-feedback.json`

For a plain (not protected) video whose folder is writable, Xama also writes a sidecar next to the video:

`<video file name>.xama-feedback.json`

Example: `Movies/Xama/clip.mp4` → `Movies/Xama/clip.mp4.xama-feedback.json`

The sidecar holds only that one movie. The aggregate file holds every movie on the phone.

### Format `xama-feedback` version 1

```json
{
  "format": "xama-feedback",
  "version": 1,
  "deviceId": "<64 hex chars from xama-device.json>",
  "model": "SM-A515F",
  "manufacturer": "samsung",
  "app": "xama",
  "appVersion": "0.5.6",
  "updatedAtUtc": "2026-12-21T12:00:00Z",
  "items": [
    {
      "videoId": "movie-id",
      "fileName": "movie.mp4",
      "title": "Movie title",
      "rating": 4,
      "ratedAtUtc": "2026-12-21T12:00:00Z",
      "liked": true,
      "favorite": false,
      "comments": [
        { "id": "uuid", "text": "Great film", "createdAtUtc": "2026-12-21T12:01:00Z" }
      ]
    }
  ]
}
```

- `rating` is 1–5. `0` means the viewer has not rated.
- Each comment has a stable `id`. Re-saving the file does not create a new id.
- `deviceId` is the same value as `xama-device.json` (see `docs/XAMA_DEVICE_FILE.md`).
- Likes and favorites stay in the app as before. Their current on/off state is also copied into this file.

X Seller looks for the three aggregate paths above, in that order. A missing file is ignored and does not block a transfer.

## 2. Shop database and export (X Seller)

On phone connect, and again when a transfer starts, X Seller reads the phone file and merges it into `Documents\XSeller\ledger.db`:

- `feedback_ratings` primary key `(DeviceId, VideoId)` — a newer `ratedAtUtc` replaces the old stars
- `feedback_comments` primary key `(DeviceId, CommentId)` — the same comment is stored once

Because this is the same SQLite file as sales, the hidden encrypted backups in `docs/BACKUPS.md` cover it.

Admin → **Ratings** shows the saved rows and can export:

### Format `xseller-feedback-export` version 1

```json
{
  "format": "xseller-feedback-export",
  "version": 1,
  "shopName": "Shop name",
  "shopId": "shop-id",
  "exportedAtUtc": "2026-12-21T12:00:00Z",
  "ratings": [
    {
      "deviceId": "...",
      "deviceModel": "SM-A515F",
      "videoId": "movie-id",
      "fileName": "movie.mp4",
      "title": "Movie title",
      "rating": 4,
      "ratedAtUtc": "...",
      "liked": true,
      "favorite": false,
      "syncedAtUtc": "..."
    }
  ],
  "comments": [
    {
      "deviceId": "...",
      "deviceModel": "SM-A515F",
      "videoId": "movie-id",
      "fileName": "movie.mp4",
      "title": "Movie title",
      "commentId": "uuid",
      "text": "Great film",
      "createdAtUtc": "...",
      "syncedAtUtc": "..."
    }
  ]
}
```

Copy that JSON to USB and take it to the admin PC.

## 3. Producer file (Shamm Master)

Shamm Master → **Ratings…** imports one or more shop exports. Duplicate shop+phone+movie ratings and shop+phone+comment ids are kept once. The screen shows, per movie: average rating, number of ratings, number of comments.

**Export all movies** or **Export selected movie** writes:

### Format `shamm-producer-feedback` version 1

```json
{
  "format": "shamm-producer-feedback",
  "version": 1,
  "exportedAtUtc": "2026-12-21T12:00:00Z",
  "compiledBy": "Shamm Master",
  "movies": [
    {
      "videoId": "movie-id",
      "title": "Movie title",
      "fileName": "movie.mp4",
      "averageRating": 4.25,
      "ratingCount": 8,
      "commentCount": 3,
      "ratings": [
        { "shopName": "Shop", "shopId": "...", "deviceId": "...", "rating": 5, "ratedAtUtc": "..." }
      ],
      "comments": [
        { "shopName": "Shop", "shopId": "...", "deviceId": "...", "commentId": "uuid", "text": "Great film", "createdAtUtc": "..." }
      ]
    }
  ]
}
```

A future producer app should:

1. Reject a file whose `format` is not `shamm-producer-feedback`.
2. Accept `version` 1. Ignore unknown extra fields.
3. Show each movie’s `averageRating`, `ratingCount`, `commentCount`, then the comment list.

Shamm Master can also open a producer file and show the same movies and comments offline.
