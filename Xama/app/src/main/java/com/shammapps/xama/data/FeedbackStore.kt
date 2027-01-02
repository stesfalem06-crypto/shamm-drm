package com.shammapps.xama.data

import android.content.Context
import android.media.MediaScannerConnection
import android.os.Build
import android.os.Environment
import com.shammapps.xama.BuildConfig
import com.shammapps.xama.storage.XamaStorage
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import java.util.UUID

/**
 * Saves ratings and comments next to the videos:
 *  - Android/media/com.shammapps.xama/xama-feedback.json  (always writable, MTP-visible)
 *  - Download/Xama/xama-feedback.json and .xama-feedback.json
 *  - a sidecar "<fileName>.xama-feedback.json" beside a plain video when that folder is writable
 * Survives app restarts. Identifies the movie (videoId / fileName / title) and the phone (deviceId).
 */
object FeedbackStore {
    private val lock = Any()
    @Volatile private var cached: FeedbackFormat.FileDoc? = null
    private val writer = java.util.concurrent.Executors.newSingleThreadExecutor()

    fun load(context: Context): FeedbackFormat.FileDoc {
        cached?.let { return it }
        synchronized(lock) {
            cached?.let { return it }
            for (f in aggregateFiles(context)) {
                val parsed = readFile(f) ?: continue
                cached = parsed
                return parsed
            }
            return emptyDoc(context).also { cached = it }
        }
    }

    fun item(context: Context, videoId: String): FeedbackFormat.Item? =
        FeedbackFormat.find(load(context), videoId)

    fun rate(context: Context, video: LocalVideo, stars: Int): FeedbackFormat.Item {
        val now = utcNow()
        return mutate(context, video) { cur ->
            cur.copy(rating = stars.coerceIn(1, 5), ratedAtUtc = now)
        }
    }

    fun addComment(context: Context, video: LocalVideo, text: String): FeedbackFormat.Item? {
        val clean = text.trim().take(FeedbackFormat.MAX_COMMENT)
        if (clean.isEmpty()) return item(context, video.id)
        val comment = FeedbackFormat.Comment(
            id = UUID.randomUUID().toString(),
            text = clean,
            createdAtUtc = utcNow(),
        )
        return mutate(context, video) { cur -> cur.copy(comments = cur.comments + comment) }
    }

    /** Keep like/favorite flags in the sidecar so the shop export can include them. */
    fun syncMarks(context: Context, video: LocalVideo) {
        mutate(context, video) { cur ->
            cur.copy(
                liked = Favorites.isLiked(context, video.id),
                favorite = Favorites.isFav(context, video.id),
            )
        }
    }

    private fun mutate(
        context: Context,
        video: LocalVideo,
        edit: (FeedbackFormat.Item) -> FeedbackFormat.Item,
    ): FeedbackFormat.Item {
        synchronized(lock) {
            val doc = loadUnlocked(context)
            val existing = FeedbackFormat.find(doc, video.id) ?: FeedbackFormat.Item(videoId = video.id)
            val updated = edit(
                existing.copy(
                    videoId = video.id,
                    fileName = fileNameOf(video),
                    title = video.title,
                    liked = Favorites.isLiked(context, video.id),
                    favorite = Favorites.isFav(context, video.id),
                )
            )
            val next = FeedbackFormat.upsert(
                doc.copy(
                    deviceId = XamaStorage.deviceIdHex(context),
                    model = Build.MODEL ?: "",
                    manufacturer = Build.MANUFACTURER ?: "",
                    app = "xama",
                    appVersion = BuildConfig.VERSION_NAME,
                    updatedAtUtc = utcNow(),
                ),
                updated,
            )
            val app = context.applicationContext
            writer.execute { writeAll(app, next, video) }
            cached = next
            return FeedbackFormat.find(next, video.id) ?: updated
        }
    }

    private fun loadUnlocked(context: Context): FeedbackFormat.FileDoc {
        cached?.let { return it }
        for (f in aggregateFiles(context)) {
            val parsed = readFile(f) ?: continue
            cached = parsed
            return parsed
        }
        return emptyDoc(context).also { cached = it }
    }

    private fun emptyDoc(context: Context) = FeedbackFormat.FileDoc(
        deviceId = try { XamaStorage.deviceIdHex(context) } catch (_: Exception) { "" },
        model = Build.MODEL ?: "",
        manufacturer = Build.MANUFACTURER ?: "",
        appVersion = BuildConfig.VERSION_NAME,
        updatedAtUtc = utcNow(),
    )

    private fun writeAll(context: Context, doc: FeedbackFormat.FileDoc, video: LocalVideo) {
        val json = FeedbackFormat.toJson(doc)
        val written = ArrayList<File>()
        for (f in aggregateFiles(context)) {
            try {
                f.parentFile?.mkdirs()
                f.writeText(json)
                written.add(f)
            } catch (_: Exception) {
                if (f.parentFile?.name == "Xama") writeViaMediaStore(context, f.name, json)
            }
        }
        writeSidecar(video, doc, written)
        if (written.isNotEmpty()) {
            try {
                MediaScannerConnection.scanFile(context, written.map { it.absolutePath }.toTypedArray(), null, null)
            } catch (_: Exception) {
            }
        }
    }

    private fun writeSidecar(video: LocalVideo, doc: FeedbackFormat.FileDoc, written: MutableList<File>) {
        val path = video.filePath
        if (path.isBlank() || video.isEncrypted) return
        val videoFile = File(path)
        val dir = videoFile.parentFile ?: return
        if (!dir.exists() || !dir.canWrite()) return
        val item = FeedbackFormat.find(doc, video.id) ?: return
        val sidecarDoc = doc.copy(items = listOf(item))
        val sidecar = File(dir, FeedbackFormat.sidecarName(fileNameOf(video)))
        try {
            sidecar.writeText(FeedbackFormat.toJson(sidecarDoc))
            written.add(sidecar)
        } catch (_: Exception) {
        }
    }

    fun aggregateFiles(context: Context): List<File> {
        val downloadXama = File(XamaStorage.publicDir(Environment.DIRECTORY_DOWNLOADS), "Xama")
        return listOf(
            File(XamaStorage.mediaDir(context), FeedbackFormat.FILE_NAME),
            File(downloadXama, FeedbackFormat.FILE_NAME),
            File(downloadXama, FeedbackFormat.FILE_NAME_DOT),
        )
    }

    private fun readFile(f: File): FeedbackFormat.FileDoc? {
        return try {
            if (!f.exists() || f.length() == 0L) null
            else FeedbackFormat.parse(f.readText())
        } catch (_: Exception) {
            null
        }
    }

    private fun writeViaMediaStore(context: Context, name: String, json: String): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return false
        return try {
            val resolver = context.contentResolver
            val collection = android.provider.MediaStore.Downloads.EXTERNAL_CONTENT_URI
            val rel = Environment.DIRECTORY_DOWNLOADS + "/Xama/"
            val existing = resolver.query(
                collection, arrayOf(android.provider.MediaStore.MediaColumns._ID),
                "${android.provider.MediaStore.MediaColumns.RELATIVE_PATH}=? AND ${android.provider.MediaStore.MediaColumns.DISPLAY_NAME}=?",
                arrayOf(rel, name), null
            )?.use { c ->
                if (c.moveToFirst()) android.content.ContentUris.withAppendedId(collection, c.getLong(0)) else null
            }
            val uri = existing ?: resolver.insert(collection, android.content.ContentValues().apply {
                put(android.provider.MediaStore.MediaColumns.DISPLAY_NAME, name)
                put(android.provider.MediaStore.MediaColumns.MIME_TYPE, "application/json")
                put(android.provider.MediaStore.MediaColumns.RELATIVE_PATH, rel)
            }) ?: return false
            resolver.openOutputStream(uri, "wt")?.use { it.write(json.toByteArray(Charsets.UTF_8)) } ?: return false
            true
        } catch (_: Exception) {
            false
        }
    }

    fun fileNameOf(video: LocalVideo): String {
        if (video.displayName.isNotBlank()) return video.displayName
        if (video.filePath.isNotBlank()) return File(video.filePath).name
        return video.title
    }

    fun utcNow(): String {
        val fmt = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss'Z'", Locale.US)
        fmt.timeZone = TimeZone.getTimeZone("UTC")
        return fmt.format(Date())
    }
}
