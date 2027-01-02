package com.shammapps.xama.data

import android.content.Context
import android.media.MediaScannerConnection
import android.os.Build
import android.os.Environment
import android.os.Looper
import com.google.gson.Gson
import com.shammapps.xama.crypto.ShammKeyResolver
import com.shammapps.xama.storage.XamaStorage
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone
import java.util.concurrent.Executors

/**
 * Writes xama-receipts.json where X Seller can read it over MTP.
 * Mirrors the same places as xama-device.json. A write failure is ignored.
 */
object ReceiptStore {
    private val gson = Gson()
    private val lock = Any()
    private val writer = Executors.newSingleThreadExecutor { task ->
        Thread(task, "xama-receipts").apply { isDaemon = true }
    }

    fun note(context: Context, videoId: String, keyBytes: ByteArray, vidSize: Long) {
        if (videoId.isBlank() || keyBytes.isEmpty() || vidSize <= 0L) return
        val app = context.applicationContext
        val keyCopy = keyBytes.copyOf()
        val work = Runnable {
            try {
                if (!ShammKeyResolver(app).unwrapsOnThisPhone(keyCopy)) return@Runnable
                append(app, videoId, ReceiptLedger.sha256Hex(keyCopy), vidSize)
            } catch (_: Throwable) {
            } finally {
                keyCopy.fill(0)
            }
        }
        if (Looper.myLooper() == Looper.getMainLooper()) writer.execute(work) else work.run()
    }

    fun noteFile(context: Context, videoId: String, keyFile: File, vidSize: Long) {
        try {
            if (!keyFile.isFile) return
            note(context, videoId, keyFile.readBytes(), vidSize)
        } catch (_: Throwable) {
        }
    }

    /** Re-scan existing receipt files so Windows MTP lists them after a replug. */
    fun publishExisting(context: Context) {
        writer.execute {
            try {
                val files = targets(context).filter { it.isFile }
                if (files.isNotEmpty()) scan(context, files)
            } catch (_: Throwable) {
            }
        }
    }

    private fun append(context: Context, videoId: String, keySha256: String, vidSize: Long) {
        synchronized(lock) {
            val current = read(context)
            val receipt = ReceiptLedger.Receipt(videoId, keySha256, vidSize, utcNow())
            val next = ReceiptLedger.append(current, receipt)
            if (next === current || next == current) return
            val json = gson.toJson(ReceiptLedger.FileDoc(receipts = next))
            val written = ArrayList<File>()
            for (target in targets(context)) {
                if (writeAtomic(context, target, json)) written.add(target)
            }
            if (written.isNotEmpty()) scan(context, written)
        }
    }

    private fun read(context: Context): List<ReceiptLedger.Receipt> {
        for (file in targets(context)) {
            try {
                if (!file.isFile) continue
                val doc = gson.fromJson(file.readText(), ReceiptLedger.FileDoc::class.java) ?: continue
                if (doc.format == ReceiptLedger.FORMAT && doc.receipts.isNotEmpty()) return doc.receipts
            } catch (_: Exception) {
            }
        }
        return emptyList()
    }

    private fun targets(context: Context): List<File> {
        val download = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), "Xama")
        return listOf(
            File(XamaStorage.mediaDir(context), ReceiptLedger.FILE_NAME),
            File(download, ".xama-receipts.json"),
            File(download, ReceiptLedger.FILE_NAME),
        )
    }

    private fun writeAtomic(context: Context, target: File, json: String): Boolean {
        return try {
            target.parentFile?.mkdirs()
            val tmp = File(target.parentFile, target.name + ".tmp")
            tmp.writeText(json, Charsets.UTF_8)
            if (target.exists()) target.delete()
            if (!tmp.renameTo(target)) {
                target.writeText(json, Charsets.UTF_8)
                tmp.delete()
            }
            true
        } catch (_: Exception) {
            if (target.parentFile?.name == "Xama") writeViaMediaStore(context, target.name, json) else false
        }
    }

    private fun writeViaMediaStore(context: Context, name: String, json: String): Boolean {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return false
        return try {
            val resolver = context.contentResolver
            val collection = android.provider.MediaStore.Downloads.EXTERNAL_CONTENT_URI
            val rel = Environment.DIRECTORY_DOWNLOADS + "/Xama/"
            val existing = resolver.query(
                collection,
                arrayOf(android.provider.MediaStore.MediaColumns._ID),
                "${android.provider.MediaStore.MediaColumns.RELATIVE_PATH}=? AND ${android.provider.MediaStore.MediaColumns.DISPLAY_NAME}=?",
                arrayOf(rel, name),
                null,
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

    private fun scan(context: Context, files: List<File>) {
        try {
            MediaScannerConnection.scanFile(context, files.map { it.absolutePath }.toTypedArray(), null, null)
        } catch (_: Exception) {
        }
    }

    private fun utcNow(): String {
        val fmt = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss'Z'", Locale.US)
        fmt.timeZone = TimeZone.getTimeZone("UTC")
        return fmt.format(Date())
    }
}
