package com.shammapps.xama.storage

import android.content.ContentValues
import android.content.Context
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import java.io.File

/** Writes a public Download file through MediaStore when direct File writes are blocked. */
object PublicDownloads {
    fun writeFile(context: Context, dest: File, source: File): Boolean {
        if (Build.VERSION.SDK_INT < 29) return false
        return try {
            val rel = relativeUnderDownload(dest) ?: return false
            val values = ContentValues().apply {
                put(MediaStore.MediaColumns.DISPLAY_NAME, dest.name)
                put(MediaStore.MediaColumns.MIME_TYPE, "application/octet-stream")
                put(MediaStore.MediaColumns.RELATIVE_PATH, rel)
                put(MediaStore.MediaColumns.IS_PENDING, 1)
            }
            val resolver = context.contentResolver
            val collection = if (rel.startsWith("Download/")) MediaStore.Downloads.EXTERNAL_CONTENT_URI
            else MediaStore.Files.getContentUri("external")
            val uri = resolver.insert(collection, values) ?: return false
            resolver.openOutputStream(uri)?.use { out -> source.inputStream().use { it.copyTo(out) } } ?: return false
            values.clear()
            values.put(MediaStore.MediaColumns.IS_PENDING, 0)
            resolver.update(uri, values, null, null)
            true
        } catch (_: Exception) {
            false
        }
    }

    fun relativeUnderDownload(dest: File): String? {
        val path = dest.absolutePath.replace('\\', '/')
        val markers = listOf("/Download/", "/Movies/", "/Music/", "/DCIM/", "/Pictures/")
        val marker = markers.firstOrNull { path.contains(it) } ?: return null
        val idx = path.indexOf(marker)
        val parent = path.substring(idx + 1).substringBeforeLast('/', "")
        return if (parent.isBlank()) null else "$parent/"
    }
}
