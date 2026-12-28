package com.shammapps.xama.data

import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import java.io.File

/** Deletes a library video from disk and MediaStore when the app is allowed to. */
object VideoDelete {
    fun consent(context: Context, video: LocalVideo): android.content.IntentSender? {
        if (Build.VERSION.SDK_INT < 30) return null
        val uri = video.contentUri?.takeIf { it.isNotBlank() } ?: return null
        return try {
            MediaStore.createDeleteRequest(context.contentResolver, listOf(Uri.parse(uri))).intentSender
        } catch (_: Exception) {
            null
        }
    }

    fun deleteNow(context: Context, video: LocalVideo): Boolean {
        var gone = false
        val path = video.filePath
        if (path.isNotBlank()) {
            val file = File(path)
            gone = !file.exists() || file.delete()
        }
        val uri = video.contentUri
        if (!uri.isNullOrBlank()) {
            try {
                val removed = context.contentResolver.delete(Uri.parse(uri), null, null)
                if (removed > 0) gone = true
            } catch (_: Exception) {
            }
            if (!stillThere(context, uri)) gone = true
        }
        if (path.isNotBlank() && File(path).exists()) gone = false
        if (!uri.isNullOrBlank() && stillThere(context, uri)) gone = false
        return gone
    }

    private fun stillThere(context: Context, uri: String): Boolean = try {
        context.contentResolver.query(Uri.parse(uri), arrayOf(MediaStore.MediaColumns._ID), null, null, null)
            ?.use { it.moveToFirst() } == true
    } catch (_: Exception) {
        false
    }
}
