package com.shammapps.xama.data

import android.content.ContentUris
import android.content.Context
import android.database.Cursor
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import com.google.gson.Gson
import com.shammapps.xama.storage.LibraryPaths
import com.shammapps.xama.storage.XamaStorage
import java.io.File

class VideoRepository(private val context: Context) {
    private val gson = Gson()

    /**
     * Full library: protected videos, device videos (MediaStore on every volume),
     * files in the app's `plain` folder (video + audio), shop-drop folders, a
     * MediaStore Files pass for extensions the Video/Audio tables missed, and a
     * filesystem walk of internal storage + SD card when the app is allowed to.
     *
     * Plain files pushed into the app folder are often also copied to a public
     * folder (e.g. Movies/Xama) and therefore show up again via MediaStore; those
     * duplicates are collapsed by file name + size (or by resolved path).
     */
    fun loadAll(): List<LocalVideo> =
        com.shammapps.xama.privatefolder.PrivateStore.filterPublic(context, mergeLibrary(loadFast(), loadWalk()))

    /**
     * Fast path: MediaStore + shop folders + protected packages.
     * Does not walk the filesystem, so the library can appear immediately.
     */
    fun loadFast(): List<LocalVideo> {
        PackageSettle.beginScan()
        try { XamaStorage.importMediaIncoming(context) } catch (_: Exception) {}
        return com.shammapps.xama.privatefolder.PrivateStore.filterPublic(
            context,
            mergeLibrary(
                loadIncoming(),
                loadDeviceVideos(),
                loadDeviceAudio(),
                loadMediaStoreFiles(),
                loadAppPlain(),
                loadXamaPublicFolders(),
                ProtectedLibrary.loadIndexed(context),
            ),
        )
    }

    /** Slow path: receive folders, and every folder when Scan all is on. */
    fun loadWalk(): List<LocalVideo> {
        if (!XamaStorage.canWalkStorage(context)) return emptyList()
        return try {
            com.shammapps.xama.privatefolder.PrivateStore.filterPublic(
                context,
                walkStorage(full = XamaStorage.scanAllEnabled(context)),
            )
        } catch (_: Throwable) {
            emptyList()
        }
    }

    fun mergeLibrary(vararg lists: List<LocalVideo>): List<LocalVideo> {
        val seen = HashSet<String>()
        val fileKeys = HashSet<String>()
        val out = ArrayList<LocalVideo>(lists.sumOf { it.size })

        fun fileKey(v: LocalVideo): String? {
            val name = v.displayName.ifBlank { v.filePath.substringAfterLast('/') }
            if (name.isBlank() || v.sizeBytes <= 0) return null
            return name.lowercase() + ":" + v.sizeBytes
        }

        fun addAll(list: List<LocalVideo>) {
            for (v in list) {
                val key = v.contentUri ?: v.filePath.ifEmpty { v.id }
                if (!seen.add(key)) continue
                if (v.filePath.isNotEmpty() && !seen.add("path:" + v.filePath)) continue
                if (v.isEncrypted) {
                    if (!fileKeys.add("enc:" + v.id)) continue
                } else {
                    val fk = fileKey(v)
                    if (fk != null && !fileKeys.add(fk)) continue
                }
                out.add(v)
            }
        }
        for (list in lists) addAll(list)
        return out
    }

    fun loadFolders(videos: List<LocalVideo> = loadAll()): List<VideoFolder> {
        return videos
            .filter { !it.isAudio }
            .groupBy { it.folderName.ifBlank { "Other" } }
            .map { (name, list) -> VideoFolder(name, list.size, list) }
            .sortedWith(
                compareByDescending<VideoFolder> { it.name == "Protected" }
                    .thenByDescending { it.videoCount }
                    .thenBy { it.name.lowercase() }
            )
    }

    fun loadIncoming(): List<LocalVideo> {
        val dirs = ArrayList<File>()
        dirs.addAll(com.shammapps.xama.crypto.ShammKeyResolver.incomingDirs(context))
        dirs.addAll(XamaStorage.incomingDropDirs(context))
        val out = ArrayList<LocalVideo>()
        val seen = HashSet<String>()
        for (dir in dirs.distinctBy { it.absolutePath }) {
            if (!dir.exists()) continue
            dir.listFiles { f -> f.extension == "shammmeta" }?.forEach { metaFile ->
                try {
                    val meta = gson.fromJson(metaFile.readText(), ShammMeta::class.java)
                    val videoFile = File(dir, "${meta.VideoId}.shammvid")
                    val keyFile = File(dir, "${meta.VideoId}.shammkey")
                    if (!videoFile.exists() || !keyFile.exists()) {
                        PackageSettle.defer()
                        return@forEach
                    }
                    val newest = maxOf(videoFile.lastModified(), keyFile.lastModified(), metaFile.lastModified())
                    val header = keyFile.inputStream().use { input ->
                        val buf = ByteArray(8)
                        val n = input.read(buf)
                        if (n > 0) buf.copyOf(n) else null
                    }
                    val stable = PackageSettle.stable(
                        "in|" + dir.absolutePath + "|" + meta.VideoId.lowercase(),
                        videoFile.length(), keyFile.length(), metaFile.length(),
                    )
                    if (!stable ||
                        !ProtectedPackage.keyLooksComplete(keyFile.length(), header) ||
                        !ProtectedPackage.payloadReady(videoFile.length(), meta.OriginalSizeBytes, newest, System.currentTimeMillis())
                    ) {
                        PackageSettle.defer()
                        return@forEach
                    }
                    if (!seen.add(meta.VideoId)) return@forEach
                    out.add(
                        LocalVideo(
                            id = meta.VideoId,
                            title = meta.Title,
                            filePath = videoFile.absolutePath,
                            isEncrypted = true,
                            ivBase64 = meta.IvBase64,
                            isVertical = meta.IsVertical,
                            folderName = "Protected",
                            dateAddedSec = metaFile.lastModified() / 1000,
                            isPdf = meta.ContentType.equals("pdf", ignoreCase = true),
                            posterPath = com.shammapps.xama.util.Posters.resolveShipped(
                                context, dir, meta.VideoId, meta.PosterBase64
                            ),
                        )
                    )
                } catch (_: Exception) { }
            }
        }
        return out
    }

    /** Plain (unprotected) files dropped into the app's private `plain` folder. */
    fun loadAppPlain(): List<LocalVideo> {
        val dir = File(context.getExternalFilesDir(null), "plain")
        if (!dir.exists()) return emptyList()
        val files = dir.listFiles { f ->
            val ext = f.extension.lowercase()
            f.isFile && (ext in VIDEO_EXTS || ext in AUDIO_EXTS)
        } ?: return emptyList()
        val readTags = files.size <= 60
        return files.sortedByDescending { it.lastModified() }.map { f ->
            val isAudio = f.extension.lowercase() in AUDIO_EXTS
            var title = f.nameWithoutExtension
            var artist = ""
            var album = ""
            var duration = 0L
            if (isAudio && readTags) {
                val r = MediaMetadataRetriever()
                try {
                    r.setDataSource(f.absolutePath)
                    r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_TITLE)?.takeIf { it.isNotBlank() }?.let { title = it }
                    artist = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST).orEmpty()
                    album = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ALBUM).orEmpty()
                    duration = r.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull() ?: 0L
                } catch (_: Throwable) {
                } finally {
                    try { r.release() } catch (_: Exception) {}
                }
            }
            LocalVideo(
                id = "plain-${f.name}",
                title = title,
                filePath = f.absolutePath,
                isEncrypted = false,
                isVertical = false,
                folderName = "X Player",
                isAudio = isAudio,
                artist = artist,
                album = album,
                durationMs = duration,
                sizeBytes = f.length(),
                displayName = f.name,
                dateAddedSec = f.lastModified() / 1000,
            )
        }
    }

    private fun fileItem(f: File, folder: String): LocalVideo {
        val isAudio = f.extension.lowercase() in AUDIO_EXTS
        return LocalVideo(
            id = "file-" + f.absolutePath.hashCode().toString(16) + "-" + f.length(),
            title = f.nameWithoutExtension,
            filePath = f.absolutePath,
            isEncrypted = false,
            folderName = folder,
            isAudio = isAudio,
            sizeBytes = f.length(),
            displayName = f.name,
            dateAddedSec = f.lastModified() / 1000,
        )
    }

    private fun isMedia(f: File): Boolean {
        val ext = f.extension.lowercase()
        return f.isFile && (ext in VIDEO_EXTS || ext in AUDIO_EXTS) && f.length() > 0
    }

    /** Plain files the shop PC copies over MTP into Movies/Xama, Music/Xama, Download/Xama. */
    fun loadXamaPublicFolders(): List<LocalVideo> {
        val out = ArrayList<LocalVideo>()
        for (dir in XamaStorage.plainDirs(context)) {
            dir.listFiles()?.filter { isMedia(it) }?.forEach { out.add(fileItem(it, "X Player")) }
        }
        return out
    }

    /**
     * Receive folders (SHAREit, Xender, Bluetooth, WhatsApp, ...) are always walked when
     * storage access allows it; "Scan all folders" additionally walks every mounted
     * volume (internal storage, SD card, USB), including hidden folders and
     * Android/media. Android/data is only readable on Android 10 and older. Results
     * are cached per directory, so repeat scans only re-list folders that changed.
     * Complete protected packages found on the way stay in the folder where they
     * landed and play from there. Incoming drop folders are still imported.
     */
    fun walkStorage(full: Boolean, maxFiles: Int = 200_000): List<LocalVideo> {
        val scanner = com.shammapps.xama.storage.StorageScanner(context)
        val roots = scanner.receiveRoots().toMutableList()
        if (full) roots.addAll(XamaStorage.storageRoots(context))
        val found = scanner.walk(roots, { name ->
            val ext = name.substringAfterLast('.', "").lowercase()
            ext in VIDEO_EXTS || ext in AUDIO_EXTS || LibraryPaths.isProtectedSidecar(name)
        }, maxFiles = maxFiles)
        val protectedFiles = found.filter { LibraryPaths.isProtectedSidecar(it.file.name) }.map { it.file }
        val protected = ProtectedLibrary.fromWalk(context, protectedFiles)
        val primary = XamaStorage.root().absolutePath
        val plain = found.filter { !LibraryPaths.isProtectedSidecar(it.file.name) }.map { f ->
            val path = f.file.absolutePath
            val parent = f.file.parentFile?.name.orEmpty()
            val grouped = f.folderLabel.ifBlank { parent }.ifBlank { "Other" }
            val folder = if (!LibraryPaths.isPrimaryStoragePath(path, primary)) "SD card · $grouped" else grouped
            LocalVideo(
                id = "file-" + path.hashCode().toString(16) + "-" + f.size,
                title = f.file.nameWithoutExtension,
                filePath = path,
                isEncrypted = false,
                isVertical = false,
                durationMs = 0L,
                folderName = folder,
                isAudio = f.file.extension.lowercase() in AUDIO_EXTS,
                sizeBytes = f.size,
                displayName = f.file.name,
                dateAddedSec = f.mtime / 1000,
            )
        }
        return plain + protected
    }

    /** MediaStore scan of every mounted volume (internal + SD card + USB). */
    fun loadDeviceVideos(): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        for (volume in mediaVolumes()) {
            results.addAll(queryVideos(volume))
        }
        return results
    }

    private fun queryVideos(volume: String): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        val collection: Uri = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            MediaStore.Video.Media.getContentUri(volume)
        } else {
            MediaStore.Video.Media.EXTERNAL_CONTENT_URI
        }
        val cols = arrayListOf(
            MediaStore.Video.Media._ID,
            MediaStore.Video.Media.DISPLAY_NAME,
            MediaStore.Video.Media.DURATION,
            MediaStore.Video.Media.WIDTH,
            MediaStore.Video.Media.HEIGHT,
            MediaStore.Video.Media.BUCKET_DISPLAY_NAME,
            MediaStore.Video.Media.SIZE,
            MediaStore.Video.Media.DATE_ADDED,
            MediaStore.Video.Media.DATA,
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            cols.add(MediaStore.Video.Media.ORIENTATION)
            cols.add(MediaStore.Video.Media.RELATIVE_PATH)
            cols.add(MediaStore.Video.Media.VOLUME_NAME)
            cols.add(MediaStore.Video.Media.IS_PENDING)
        }
        val sort = "${MediaStore.Video.Media.DATE_ADDED} DESC"
        val primary = XamaStorage.root().absolutePath
        try {
            context.contentResolver.query(collection, cols.toTypedArray(), pendingSelection(), null, sort)?.use { cursor ->
                val idCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media._ID)
                val nameCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.DISPLAY_NAME)
                val durCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.DURATION)
                val wCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.WIDTH)
                val hCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.HEIGHT)
                val bucketCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.BUCKET_DISPLAY_NAME)
                val sizeCol = cursor.getColumnIndex(MediaStore.Video.Media.SIZE)
                val dateCol = cursor.getColumnIndex(MediaStore.Video.Media.DATE_ADDED)
                val dataCol = cursor.getColumnIndex(MediaStore.Video.Media.DATA)
                val rotCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    cursor.getColumnIndex(MediaStore.Video.Media.ORIENTATION) else -1
                val relCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    cursor.getColumnIndex(MediaStore.Video.Media.RELATIVE_PATH) else -1
                val volCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    cursor.getColumnIndex(MediaStore.Video.Media.VOLUME_NAME) else -1

                while (cursor.moveToNext()) {
                    val id = cursor.getLong(idCol)
                    val name = cursor.getString(nameCol) ?: "Video"
                    if (LibraryPaths.isProtectedSidecar(name)) continue
                    val durationMs = cursor.getLong(durCol)
                    val rawW = cursor.getInt(wCol)
                    val rawH = cursor.getInt(hCol)
                    val rot = if (rotCol >= 0) cursor.getInt(rotCol) else 0
                    val swap = rot == 90 || rot == 270
                    val width = if (swap) rawH else rawW
                    val height = if (swap) rawW else rawH
                    val bucket = cursor.getString(bucketCol)?.takeIf { it.isNotBlank() }
                    val path = stringCol(cursor, dataCol)
                    val relative = stringCol(cursor, relCol)
                    val volName = stringCol(cursor, volCol).ifBlank { volume }
                    val folder = LibraryPaths.folderLabel(path, relative, bucket, volName, primary)
                    val contentUri = ContentUris.withAppendedId(collection, id).toString()
                    results.add(
                        LocalVideo(
                            id = "ms-$volume-$id",
                            title = name.substringBeforeLast('.').ifBlank { name },
                            filePath = path,
                            contentUri = contentUri,
                            isEncrypted = false,
                            isVertical = height > width && height > 0,
                            durationMs = durationMs,
                            folderName = folder,
                            sizeBytes = if (sizeCol >= 0) cursor.getLong(sizeCol) else 0L,
                            displayName = name,
                            dateAddedSec = if (dateCol >= 0) cursor.getLong(dateCol) else 0L,
                            width = width,
                            height = height,
                        )
                    )
                }
            }
        } catch (_: SecurityException) {
        } catch (_: Exception) {
            // DATA / VOLUME_NAME can fail on some OEMs; retry with a safer projection.
            if (cols.contains(MediaStore.Video.Media.DATA)) {
                return queryVideosSafe(volume)
            }
        }
        return results
    }

    /** Fallback projection when DATA is rejected by scoped storage. */
    private fun queryVideosSafe(volume: String): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        val collection: Uri = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            MediaStore.Video.Media.getContentUri(volume)
        } else {
            MediaStore.Video.Media.EXTERNAL_CONTENT_URI
        }
        val cols = arrayOf(
            MediaStore.Video.Media._ID,
            MediaStore.Video.Media.DISPLAY_NAME,
            MediaStore.Video.Media.DURATION,
            MediaStore.Video.Media.WIDTH,
            MediaStore.Video.Media.HEIGHT,
            MediaStore.Video.Media.BUCKET_DISPLAY_NAME,
            MediaStore.Video.Media.SIZE,
            MediaStore.Video.Media.DATE_ADDED,
        )
        val primary = XamaStorage.root().absolutePath
        try {
            context.contentResolver.query(collection, cols, pendingSelection(), null, "${MediaStore.Video.Media.DATE_ADDED} DESC")?.use { cursor ->
                val idCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media._ID)
                val nameCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.DISPLAY_NAME)
                val durCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.DURATION)
                val wCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.WIDTH)
                val hCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.HEIGHT)
                val bucketCol = cursor.getColumnIndexOrThrow(MediaStore.Video.Media.BUCKET_DISPLAY_NAME)
                val sizeCol = cursor.getColumnIndex(MediaStore.Video.Media.SIZE)
                val dateCol = cursor.getColumnIndex(MediaStore.Video.Media.DATE_ADDED)
                while (cursor.moveToNext()) {
                    val id = cursor.getLong(idCol)
                    val name = cursor.getString(nameCol) ?: "Video"
                    if (LibraryPaths.isProtectedSidecar(name)) continue
                    val rawW = cursor.getInt(wCol)
                    val rawH = cursor.getInt(hCol)
                    val bucket = cursor.getString(bucketCol)?.takeIf { it.isNotBlank() }
                    results.add(
                        LocalVideo(
                            id = "ms-$volume-$id",
                            title = name.substringBeforeLast('.').ifBlank { name },
                            filePath = "",
                            contentUri = ContentUris.withAppendedId(collection, id).toString(),
                            isEncrypted = false,
                            isVertical = rawH > rawW && rawH > 0,
                            durationMs = cursor.getLong(durCol),
                            folderName = LibraryPaths.folderLabel("", null, bucket, volume, primary),
                            sizeBytes = if (sizeCol >= 0) cursor.getLong(sizeCol) else 0L,
                            displayName = name,
                            dateAddedSec = if (dateCol >= 0) cursor.getLong(dateCol) else 0L,
                            width = rawW,
                            height = rawH,
                        )
                    )
                }
            }
        } catch (_: Exception) {
        }
        return results
    }

    /** Device music via MediaStore on every volume (skips ringtones / notification sounds). */
    fun loadDeviceAudio(): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        for (volume in mediaVolumes()) {
            results.addAll(queryAudio(volume))
        }
        return results
    }

    private fun queryAudio(volume: String): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        val collection: Uri = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            MediaStore.Audio.Media.getContentUri(volume)
        } else {
            MediaStore.Audio.Media.EXTERNAL_CONTENT_URI
        }
        val cols = arrayListOf(
            MediaStore.Audio.Media._ID,
            MediaStore.Audio.Media.DISPLAY_NAME,
            MediaStore.Audio.Media.TITLE,
            MediaStore.Audio.Media.ARTIST,
            MediaStore.Audio.Media.ALBUM,
            MediaStore.Audio.Media.DURATION,
            MediaStore.Audio.Media.SIZE,
            MediaStore.Audio.Media.DATE_ADDED,
            MediaStore.Audio.Media.DATA,
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            cols.add(MediaStore.Audio.Media.BUCKET_DISPLAY_NAME)
            cols.add(MediaStore.Audio.Media.RELATIVE_PATH)
            cols.add(MediaStore.Audio.Media.VOLUME_NAME)
            cols.add(MediaStore.Audio.Media.IS_PENDING)
        }
        val selection = buildString {
            append("(")
            append("${MediaStore.Audio.Media.IS_MUSIC} != 0 OR (")
            append("${MediaStore.Audio.Media.IS_RINGTONE} = 0 AND ")
            append("${MediaStore.Audio.Media.IS_NOTIFICATION} = 0 AND ")
            append("${MediaStore.Audio.Media.IS_ALARM} = 0 AND ")
            append("${MediaStore.Audio.Media.DURATION} >= 30000)")
            append(")")
            pendingClause()?.let { append(" AND ($it)") }
        }
        val sort = "${MediaStore.Audio.Media.DATE_ADDED} DESC"
        val primary = XamaStorage.root().absolutePath
        try {
            context.contentResolver.query(collection, cols.toTypedArray(), selection, null, sort)?.use { c ->
                val idCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media._ID)
                val nameCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.DISPLAY_NAME)
                val titleCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.TITLE)
                val artistCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.ARTIST)
                val albumCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.ALBUM)
                val durCol = c.getColumnIndexOrThrow(MediaStore.Audio.Media.DURATION)
                val sizeCol = c.getColumnIndex(MediaStore.Audio.Media.SIZE)
                val dateCol = c.getColumnIndex(MediaStore.Audio.Media.DATE_ADDED)
                val dataCol = c.getColumnIndex(MediaStore.Audio.Media.DATA)
                val bucketCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    c.getColumnIndex(MediaStore.Audio.Media.BUCKET_DISPLAY_NAME) else -1
                val relCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    c.getColumnIndex(MediaStore.Audio.Media.RELATIVE_PATH) else -1
                val volCol = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
                    c.getColumnIndex(MediaStore.Audio.Media.VOLUME_NAME) else -1

                while (c.moveToNext()) {
                    val id = c.getLong(idCol)
                    val name = c.getString(nameCol) ?: "Track"
                    val path = stringCol(c, dataCol)
                    val relative = stringCol(c, relCol)
                    val volName = stringCol(c, volCol).ifBlank { volume }
                    val bucket = when {
                        bucketCol >= 0 -> c.getString(bucketCol)
                        path.isNotBlank() -> File(path).parentFile?.name
                        else -> null
                    }?.takeIf { it.isNotBlank() }
                    val rawArtist = c.getString(artistCol).orEmpty()
                    results.add(
                        LocalVideo(
                            id = "ma-$volume-$id",
                            title = c.getString(titleCol)?.takeIf { it.isNotBlank() }
                                ?: name.substringBeforeLast('.').ifBlank { name },
                            filePath = path,
                            contentUri = ContentUris.withAppendedId(collection, id).toString(),
                            isEncrypted = false,
                            durationMs = c.getLong(durCol),
                            folderName = LibraryPaths.folderLabel(path, relative, bucket ?: "Music", volName, primary),
                            isAudio = true,
                            artist = if (rawArtist == "<unknown>") "" else rawArtist,
                            album = c.getString(albumCol).orEmpty(),
                            sizeBytes = if (sizeCol >= 0) c.getLong(sizeCol) else 0L,
                            displayName = name,
                            dateAddedSec = if (dateCol >= 0) c.getLong(dateCol) else 0L,
                        )
                    )
                }
            }
        } catch (_: SecurityException) {
        } catch (_: Exception) {
        }
        return results
    }

    /**
     * MediaStore Files pass: picks up video/audio extensions that the Video or
     * Audio tables did not classify (common for MKV/TS copies and some SD-card
     * files on Samsung devices).
     */
    fun loadMediaStoreFiles(): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        for (volume in mediaVolumes()) {
            results.addAll(queryFiles(volume))
        }
        return results
    }

    private fun queryFiles(volume: String): List<LocalVideo> {
        val results = ArrayList<LocalVideo>()
        val collection: Uri = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            MediaStore.Files.getContentUri(volume)
        } else {
            MediaStore.Files.getContentUri("external")
        }
        val cols = arrayListOf(
            MediaStore.Files.FileColumns._ID,
            MediaStore.Files.FileColumns.DISPLAY_NAME,
            MediaStore.Files.FileColumns.SIZE,
            MediaStore.Files.FileColumns.DATE_ADDED,
            MediaStore.Files.FileColumns.MEDIA_TYPE,
            MediaStore.Files.FileColumns.MIME_TYPE,
            MediaStore.Files.FileColumns.DATA,
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            cols.add(MediaStore.Files.FileColumns.RELATIVE_PATH)
            cols.add(MediaStore.Files.FileColumns.VOLUME_NAME)
            cols.add(MediaStore.Files.FileColumns.DURATION)
            cols.add(MediaStore.Files.FileColumns.IS_PENDING)
        }
        // Prefer indexed media-type / mime filters. A short extension list still
        // catches Samsung SD-card copies that MediaStore left unclassified.
        val extraExts = listOf("mkv", "ts", "m2ts", "mts", "flv", "avi", "wmv", "vob", "divx", "mpg", "mpeg")
        val selection = buildString {
            append("(")
            append("${MediaStore.Files.FileColumns.MEDIA_TYPE}=${MediaStore.Files.FileColumns.MEDIA_TYPE_VIDEO}")
            append(" OR ${MediaStore.Files.FileColumns.MEDIA_TYPE}=${MediaStore.Files.FileColumns.MEDIA_TYPE_AUDIO}")
            append(" OR ${MediaStore.Files.FileColumns.MIME_TYPE} LIKE 'video/%'")
            append(" OR ${MediaStore.Files.FileColumns.MIME_TYPE} LIKE 'audio/%'")
            extraExts.forEach { _ ->
                append(" OR LOWER(${MediaStore.Files.FileColumns.DISPLAY_NAME}) LIKE ?")
            }
            append(")")
            pendingClause()?.let { append(" AND ($it)") }
        }
        val args = extraExts.map { "%.$it" }.toTypedArray()
        val primary = XamaStorage.root().absolutePath
        try {
            context.contentResolver.query(collection, cols.toTypedArray(), selection, args, null)?.use { c ->
                val idCol = c.getColumnIndexOrThrow(MediaStore.Files.FileColumns._ID)
                val nameCol = c.getColumnIndexOrThrow(MediaStore.Files.FileColumns.DISPLAY_NAME)
                val sizeCol = c.getColumnIndex(MediaStore.Files.FileColumns.SIZE)
                val dateCol = c.getColumnIndex(MediaStore.Files.FileColumns.DATE_ADDED)
                val mimeCol = c.getColumnIndex(MediaStore.Files.FileColumns.MIME_TYPE)
                val dataCol = c.getColumnIndex(MediaStore.Files.FileColumns.DATA)
                val relCol = c.getColumnIndex(MediaStore.Files.FileColumns.RELATIVE_PATH)
                val volCol = c.getColumnIndex(MediaStore.Files.FileColumns.VOLUME_NAME)
                val durCol = c.getColumnIndex(MediaStore.Files.FileColumns.DURATION)
                while (c.moveToNext()) {
                    val name = c.getString(nameCol) ?: continue
                    if (LibraryPaths.isProtectedSidecar(name)) continue
                    val isVideo = LibraryPaths.isVideoName(name)
                    val isAudio = LibraryPaths.isAudioName(name)
                    if (!isVideo && !isAudio) continue
                    val mime = stringCol(c, mimeCol)
                    if (mime.startsWith("image/")) continue
                    val id = c.getLong(idCol)
                    val playUri = ContentUris.withAppendedId(collection, id)
                    val path = stringCol(c, dataCol)
                    val relative = stringCol(c, relCol)
                    val volName = stringCol(c, volCol).ifBlank { volume }
                    results.add(
                        LocalVideo(
                            id = "mf-$volume-$id",
                            title = name.substringBeforeLast('.').ifBlank { name },
                            filePath = path,
                            contentUri = playUri.toString(),
                            isEncrypted = false,
                            durationMs = if (durCol >= 0) c.getLong(durCol) else 0L,
                            isVertical = false,
                            folderName = LibraryPaths.folderLabel(path, relative, null, volName, primary),
                            isAudio = isAudio,
                            sizeBytes = if (sizeCol >= 0) c.getLong(sizeCol) else 0L,
                            displayName = name,
                            dateAddedSec = if (dateCol >= 0) c.getLong(dateCol) else 0L,
                        )
                    )
                }
            }
        } catch (_: SecurityException) {
        } catch (_: Exception) {
        }
        return results
    }

    private fun mediaVolumes(): List<String> {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            val names = try {
                MediaStore.getExternalVolumeNames(context).toList()
            } catch (_: Exception) {
                emptyList()
            }
            if (names.isNotEmpty()) return names
            return listOf(MediaStore.VOLUME_EXTERNAL)
        }
        return listOf("external")
    }

    private fun pendingClause(): String? =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
            "${MediaStore.MediaColumns.IS_PENDING} IS NULL OR ${MediaStore.MediaColumns.IS_PENDING} = 0"
        else null

    private fun pendingSelection(): String? = pendingClause()

    /** Fill duration and orientation after the library is already on screen. One bad file is skipped. */
    fun enrichMissingMetadata(list: List<LocalVideo>): List<LocalVideo> = list.map { video ->
        if (video.isEncrypted || video.isAudio || video.isPdf || video.filePath.isBlank()) return@map video
        if (video.durationMs > 0L && (video.width > 0 || video.isVertical)) return@map video
        val info = try { probe(video.filePath) } catch (_: Throwable) { null } ?: return@map video
        video.copy(
            durationMs = if (video.durationMs > 0L) video.durationMs else info.first,
            isVertical = video.isVertical || info.second,
        )
    }

    private fun probeDuration(path: String): Long = probe(path)?.first ?: 0L

    private fun probeVertical(path: String): Boolean {
        val info = probe(path) ?: return false
        return info.second
    }

    private fun probe(path: String): Pair<Long, Boolean>? {
        if (path.isBlank()) return null
        val r = android.media.MediaMetadataRetriever()
        return try {
            r.setDataSource(path)
            val w = r.extractMetadata(android.media.MediaMetadataRetriever.METADATA_KEY_VIDEO_WIDTH)?.toIntOrNull() ?: 0
            val h = r.extractMetadata(android.media.MediaMetadataRetriever.METADATA_KEY_VIDEO_HEIGHT)?.toIntOrNull() ?: 0
            val rot = r.extractMetadata(android.media.MediaMetadataRetriever.METADATA_KEY_VIDEO_ROTATION)?.toIntOrNull() ?: 0
            val swapped = rot == 90 || rot == 270
            val width = if (swapped) h else w
            val height = if (swapped) w else h
            val dur = r.extractMetadata(android.media.MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLongOrNull() ?: 0L
            dur to (height > width && height > 0)
        } catch (_: Exception) {
            null
        } finally {
            try { r.release() } catch (_: Exception) {}
        }
    }

    private fun stringCol(c: Cursor, index: Int): String =
        if (index >= 0) try { c.getString(index).orEmpty() } catch (_: Exception) { "" } else ""

    companion object {
        val VIDEO_EXTS = LibraryPaths.VIDEO_EXTS
        val AUDIO_EXTS = LibraryPaths.AUDIO_EXTS
    }
}
