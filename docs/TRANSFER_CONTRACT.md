# X Seller transfer contract (0.5.5)

This is the contract between X Seller and X Player (Xama) for shop transfers.
X Seller 0.5.5 writes packages that match this document. X Player should keep
reading the formats below so phones that already have an older X Player still
play packages sent the old way.

Crypto is unchanged. X Seller still unwraps the shop key with `shamm_crypto`,
derives the phone key from the phone fingerprint, and wraps a device key.
The content key is never written in the clear, and the shop-wrapped key from
`.shammmeta` is never copied onto the phone.

## What the shopkeeper can do

After a search, one or many files and folders can leave X Seller in three ways:

1. Right-click **Send to Phone**, or F9.
2. Drag from the results list into a folder, including a Windows Explorer
   window and a phone shown in Explorer.
3. Ctrl+C in X Seller, then Ctrl+V in the destination folder.

Plain files and folders copy as ordinary files. They are not encrypted-transfer
counts.

An encrypted file is counted once for a given phone, and only after that
transfer succeeds. The phone identity is the fingerprint bound into
`.shammkey`, not the USB serial alone. Sending the same encrypted movie to
the same phone again does not add another ledger row and does not increase
the dashboard count. A different movie, or the same movie on a phone with a
new fingerprint, counts normally. A cancelled drag, a failed copy, or a copy
that never starts is not counted.

## Why a phone must be known before an encrypted file can be copied

`.shammvid` is encrypted with a content key. X Player can open it only when a
matching `.shammkey` is beside it (or already imported) and that key unwraps
with **this** phone's fingerprint.

The fingerprint is the same value X Seller already uses:

- USB debugging: `SHA-256(androidId|abi)` read over adb.
- File transfer (MTP): `deviceId` from `xama-device.json`. See
  `docs/XAMA_DEVICE_FILE.md`.

X Seller issues that device key at transfer time. A drag or a paste does not
tell X Seller which folder will receive the files, so the shopkeeper must have
the receiving phone connected, with X Player opened once, before copying an
encrypted file. X Seller binds the key to the phone the shopkeeper chooses. If more than one
ready phone is connected, X Seller asks which phone and does not pick one
silently. If the shopkeeper cancels that choice, nothing is copied and nothing
is counted. A weekly pass or a family group still adds the same
extra recipients the Send path already writes (`SHK2`, see
`docs/FAMILY_GROUP.md`).

If no ready phone identity is available, X Seller refuses the encrypted copy
and leaves plain files copyable. It does not drop a `.shammvid` without a
device key, and it does not write a key that any phone could open.

A package copied onto a PC folder or a USB stick is playable only after those
same files are on the phone they were bound to. Another phone cannot unwrap
that key. That is the existing DRM rule.

## Package files

For each encrypted item, every method writes the same four names X Player
already understands. `<VideoId>` is the id inside `.shammmeta`, not the movie
title.

| File | Required | Contents |
| --- | --- | --- |
| `<VideoId>.shammvid` | yes | Encrypted payload. Unchanged bytes from the shop library. |
| `<VideoId>.shammkey` | yes | Device-bound key. v1 is the raw 60-byte wrap. v2 starts with `SHK2`. Same bytes `TransferService` already builds. |
| `<VideoId>.shammthumb` | no | Public JPEG poster. Missing poster is not an error. |
| `<VideoId>.shammmeta` | yes | UTF-8 JSON `VideoMetadata`. Written last. |

`.shammmeta` keeps the fields X Player already reads: `VideoId`, `Title`,
`IvBase64`, `IsVertical`, `OriginalFileName`, `OriginalSizeBytes`,
`EncryptedAtUtc`, `TokenPrice`, optional `PosterBase64`, optional
`ContentType` (`pdf`). The shop wrap `WrappedContentKeyForShopsBase64` may
still be present because older players ignore unknown use of that field and
playback uses `.shammkey`. X Seller must not add a raw content key or a
phone-unbound key.

When X Seller writes a folder itself, it writes `.shammmeta` last. Explorer
does not keep that order. A drag or paste gives Explorer a file-drop list, and
Explorer copies those files in its own order. `.shammmeta` can appear in the
destination folder before `.shammvid` has finished copying.

X Player must ignore a package until `.shammmeta` is present and the matching
`.shammvid` and `.shammkey` sit in the same folder. Presence of `.shammmeta`
is not enough. `.shammvid` must exist and its byte length must stay unchanged
across the settle delay, so a half-copied movie is not imported. `OriginalSizeBytes`
in `.shammmeta` is the original plaintext size, not the `.shammvid` length, so
those two numbers are not required to match. `.shammkey` must be a complete
v1 key (60 bytes) or a complete `SHK2` key. The current importer already waits
about 3 seconds after the last write. Keep that guard, and add the size check.

Sidecar files (`.shammkey`, `.shammmeta`, `.shammthumb`) stay hidden from the
plain-video list. They are not separate movies.

## Where the files land

### Send to Phone (unchanged destination)

Right-click Send and F9 keep the current destinations so older phones still
receive the package:

- Protected package: first writable of `Download/XamaIncoming/` and
  `Android/media/com.shammapps.xama/incoming/`.
- Plain video: `Movies/Xama/`.
- Plain audio: `Music/Xama/`.
- Other plain files: `Download/Xama/`.

The ledger row is written only after the protected parts, including
`.shammmeta`, have been pushed.

### Drag and drop, and copy and paste

X Seller puts a file-drop list on the drag or the clipboard:

- Plain file: the original path and original file name.
- Folder: the original folder. Encrypted files found inside that folder are
  not left as bare `.shammvid` files. X Seller stages a folder copy in which
  each encrypted file is replaced by its four package files, using the names
  above, in the same relative folder.
- Encrypted file: a staged folder that contains the four package files.

Windows then copies those paths to whatever folder the shopkeeper chose,
including a phone volume in Explorer. X Seller does not rename the
destination folder. The package files keep the `<VideoId>.*` names wherever
they land.

Reading the file list is not a finished transfer. Explorer reads the clipboard
to enable Paste, and clipboard history reads it too. Explorer also often does
not report that a plain copy finished. X Seller counts an encrypted drag or
paste only after the staged package is found on the bound phone: the
`<VideoId>.shammvid`, `.shammkey`, and `.shammmeta` are present together and
their byte sizes match the staged files. X Seller checks the storage root and two levels of user folders on every
mounted volume, including an SD card. It does not walk `Android/data`.
The scan is bounded and continues a few folders at a time.
X Player must write a receipt when it imports or first accepts a package
whose key unwraps on that phone:

`Android/media/com.shammapps.xama/xama-receipts.json`

UTF-8 JSON:

```json
{"format":"xama-receipts","version":1,"receipts":[{"videoId":"...","keySha256":"<lowercase hex sha256 of the .shammkey bytes>","vidSize":123,"receivedAtUtc":"ISO-8601"}]}
```

X Seller counts the pending transfer when a receipt matches `videoId` and
`keySha256`. Pending watches are kept for 7 days and checked again when that
phone reconnects. Each pending item is counted once. Ctrl+C, opening a menu, and a
clipboard read do not count and do not write the ledger. A cancelled drag is
not counted. A copy that lands only on the PC is not counted until that
package is on the bound phone. Copying the files again and seeing the package
arrive again is a new transfer.

## What X Player must do

Keep the current key check. Playback still fails closed when `.shammkey` is
missing, truncated, or bound to another phone.

On library refresh, find a complete package in the folder where it landed,
not only in `Download/XamaIncoming` and the app incoming folder. A complete
package is `<VideoId>.shammmeta` with `<VideoId>.shammvid` and
`<VideoId>.shammkey` in the same directory. `<VideoId>.shammthumb` is optional.

Current X Player already does part of this on the slow walk:
`walkStorage` collects `.shammmeta` files and `XamaStorage.importPackages`
moves a package only when the video and key sit beside the metadata. That
walk covers the receive folders even when "Scan all" is off, and every
mounted volume when "Scan all" is on and the app can read storage.

For drag and drop to feel reliable, the X Player update on
`cursor/xama-ratings-comments-614d` should also:

1. Look for `.shammmeta` on the normal refresh, including MediaStore and the
   folders a shop copy commonly uses: `Download`, `Movies`, `Music`,
   `Documents`, the storage root, and the same folders on the SD card.
   Do not require the shopkeeper to drop only into `Download/XamaIncoming`.
2. Import a package only when `.shammvid` and `.shammkey` are both present
   next to `.shammmeta`. Leave an incomplete set alone.
3. After import, play with the existing resolver: select this phone's wrap
   from a v1 or `SHK2` key, derive the device key, unwrap, decrypt. Do not
   add a new key format.
4. Show the imported title from `.shammmeta`, and the poster from
   `<VideoId>.shammthumb` or `PosterBase64`.
5. Treat a plain file copied by drag or paste as a normal video or audio
   file. Plain files have no sidecars.
6. Keep reading packages that Send still writes into `Download/XamaIncoming`
   and `Android/media/com.shammapps.xama/incoming/`.

Until that refresh is on the phone, a package dropped outside the folders the
installed X Player already walks may sit on the phone without appearing in
the library. Dropping into `Download/XamaIncoming` remains visible to current
players. Opening X Player and allowing storage access is still required for
the walk.

## Counting rules inside X Seller

The Shop Dashboard encrypted-transfer figures (all time, today, per file)
count ledger rows whose kind is `protected` or `pass-use`. Both are encrypted
`.shammvid` transfers. A weekly-pass play is still an encrypted transfer.

These do not increment that count:

- plain files and folders
- trailer and sport-pack sync
- a drag the shopkeeper cancels
- a send or copy that throws before the package is complete
- encrypted copy refused because no phone identity was available

Right-click Send keeps writing the ledger only after a successful push, which
is the rule already used for billing.

## Limits

- Encrypted drag, copy, and paste need the receiving phone connected and
  identified. The key cannot be chosen after the files have already been
  dropped.
- The key opens on the bound phone, and on family-group phones when a family
  key was issued. It does not open on an unrelated phone.
- Drag and paste are counted only after the package is found on the bound
  phone over the existing MTP or adb connection. A copy that never reaches
  that phone is not counted.
- Right-click Send still writes the billing ledger after the push finishes.
  An encrypted drag or paste writes the same kind of ledger row only after
  the phone has the package.
- Android may hide `Android/data` from the storage walk. Shop copies should
  land in shared folders such as Download, Movies, or a folder the shopkeeper
  picks in Explorer.
- This contract does not change `shamm_crypto`, the `.shammvid` layout, or
  the v1 / `SHK2` key layout.
