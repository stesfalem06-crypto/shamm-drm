package com.shammapps.xama.privatefolder

import android.content.Context
import android.media.MediaScannerConnection
import android.net.Uri
import android.os.Environment
import android.provider.MediaStore
import com.google.gson.Gson
import com.google.gson.reflect.TypeToken
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.storage.PublicDownloads
import java.io.File

/** Offline PIN + private vault. Protected packages are hidden by id and are not moved. */
object PrivateStore {
    @Volatile var libraryDirty = false
    private const val PREFS = "xama_private"
    private val gson = Gson()
    private val lock = Any()
    @Volatile private var cachedIndex: List<PrivateItem>? = null
    @Volatile private var cachedStamp: Long = -1

    fun vaultDir(context: Context): File {
        val dir = File(context.getExternalFilesDir(null) ?: context.filesDir, "private_vault")
        dir.mkdirs()
        val nomedia = File(dir, ".nomedia")
        if (!nomedia.exists()) nomedia.writeText("")
        return dir
    }

    fun isConfigured(context: Context): Boolean =
        prefs(context).getString("pin_hash", "").orEmpty().isNotBlank()

    fun setup(context: Context, pin: String, question: String, answer: String) {
        val pinSalt = PrivatePin.newSalt()
        val ansSalt = PrivatePin.newSalt()
        prefs(context).edit()
            .putString("pin_salt", PrivatePin.toHex(pinSalt))
            .putString("pin_hash", PrivatePin.hash(pin, pinSalt))
            .putString("question", question.trim())
            .putString("ans_salt", PrivatePin.toHex(ansSalt))
            .putString("ans_hash", PrivatePin.hash(PrivatePin.normalizeAnswer(answer), ansSalt))
            .apply()
    }

    fun checkPin(context: Context, pin: String): Boolean {
        val p = prefs(context)
        return PrivatePin.verify(pin, p.getString("pin_salt", "").orEmpty(), p.getString("pin_hash", "").orEmpty())
    }

    fun question(context: Context): String = prefs(context).getString("question", "").orEmpty()

    fun checkAnswer(context: Context, answer: String): Boolean {
        val p = prefs(context)
        return PrivatePin.verify(
            PrivatePin.normalizeAnswer(answer),
            p.getString("ans_salt", "").orEmpty(),
            p.getString("ans_hash", "").orEmpty(),
        )
    }

    fun changePin(context: Context, newPin: String) {
        val salt = PrivatePin.newSalt()
        prefs(context).edit()
            .putString("pin_salt", PrivatePin.toHex(salt))
            .putString("pin_hash", PrivatePin.hash(newPin, salt))
            .apply()
    }

    fun items(context: Context): List<PrivateItem> = synchronized(lock) { readIndex(context) }

    fun hiddenIds(context: Context): Set<String> = items(context).map { it.id }.toSet()

    fun isPrivate(context: Context, video: LocalVideo): Boolean {
        if (video.id in hiddenIds(context)) return true
        return PrivateVaultIndex.isVaultPath(video.filePath, vaultDir(context).absolutePath)
    }

    fun filterPublic(context: Context, list: List<LocalVideo>): List<LocalVideo> {
        val hidden = items(context)
        val hiddenIds = hidden.map { it.id }.toSet()
        val hiddenPaths = hidden.map { it.originalPath }.filter { it.isNotBlank() }.toSet()
        val vault = vaultDir(context).absolutePath
        return list.filter { v ->
            if (v.id in hiddenIds) return@filter false
            if (PrivateVaultIndex.isVaultPath(v.filePath, vault)) return@filter false
            if (v.filePath.isNotBlank() && v.filePath in hiddenPaths) return@filter false
            true
        }
    }

    fun deleteConsent(context: Context, video: LocalVideo): android.content.IntentSender? {
        if (android.os.Build.VERSION.SDK_INT < 30) return null
        val uri = video.contentUri?.takeIf { it.isNotBlank() } ?: return null
        return try {
            MediaStore.createDeleteRequest(context.contentResolver, listOf(Uri.parse(uri))).intentSender
        } catch (_: Exception) {
            null
        }
    }

    fun hide(context: Context, video: LocalVideo): Boolean = synchronized(lock) {
        val current = readIndex(context).toMutableList()
        if (current.any { it.id == video.id }) return true
        if (video.isEncrypted) {
            current.add(
                PrivateItem(
                    id = video.id,
                    title = video.title,
                    originalPath = video.filePath,
                    originalName = video.displayName.ifBlank { video.title },
                    vaultName = "",
                    isAudio = video.isAudio,
                    isEncrypted = true,
                    ivBase64 = video.ivBase64,
                    sizeBytes = video.sizeBytes,
                    isVertical = video.isVertical,
                )
            )
            writeIndex(context, current)
            return true
        }
        val src = video.filePath.takeIf { it.isNotBlank() }?.let { File(it) }
        val originalName = src?.name?.takeIf { it.isNotBlank() }
            ?: video.displayName.ifBlank { video.title }
        val vault = vaultDir(context)
        val taken = vault.list()?.toSet().orEmpty()
        val vaultName = PrivateVaultIndex.uniqueName(originalName, taken)
        val dest = File(vault, vaultName)
        val copied = when {
            src?.isFile == true -> copyFile(src, dest) && dest.length() == src.length()
            !video.contentUri.isNullOrBlank() -> copyUri(context, video.contentUri, dest) &&
                (video.sizeBytes <= 0L || dest.length() == video.sizeBytes)
            else -> false
        }
        if (!copied || !dest.isFile || dest.length() <= 0L) {
            dest.delete()
            return false
        }
        val removed = removeSource(context, src, video.contentUri)
        if (!removed) {
            dest.delete()
            return false
        }
        current.add(
            PrivateItem(
                id = video.id,
                title = video.title,
                originalPath = src?.absolutePath ?: video.filePath,
                originalName = originalName,
                vaultName = vaultName,
                isAudio = video.isAudio,
                isEncrypted = false,
                sizeBytes = dest.length(),
                isVertical = video.isVertical,
            )
        )
        writeIndex(context, current)
        src?.absolutePath?.let { scan(context, it) }
        true
    }

    fun restore(context: Context, id: String): Boolean = synchronized(lock) {
        val current = readIndex(context).toMutableList()
        val item = current.find { it.id == id } ?: return false
        if (!item.isEncrypted) {
            val src = File(vaultDir(context), item.vaultName)
            if (!src.isFile) return false
            val originalDir = item.originalPath.takeIf { it.isNotBlank() }?.let { File(it).parentFile }
            val dirExists = originalDir?.isDirectory == true && originalDir.canWrite()
            val fallback = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
            fallback.mkdirs()
            val destDir = if (dirExists) originalDir!! else fallback
            val listed = destDir.list() ?: return false
            val taken = listed.toSet()
            val restoreFrom = item.originalPath.ifBlank { File(fallback, item.originalName).absolutePath }
            val destPath = PrivateVaultIndex.restorePath(
                restoreFrom,
                dirExists,
                fallback.absolutePath,
                taken,
            )
            val dest = File(destPath)
            dest.parentFile?.mkdirs()
            val wrote = (copyFile(src, dest) && dest.length() == src.length()) ||
                PublicDownloads.writeFile(context, dest, src)
            if (!wrote) {
                dest.delete()
                return false
            }
            if (!src.delete() && src.exists()) {
                dest.delete()
                return false
            }
            scan(context, dest.absolutePath)
        }
        current.removeAll { it.id == id }
        writeIndex(context, current)
        true
    }

    fun asVideos(context: Context): List<LocalVideo> = items(context).map { item ->
        val path = if (item.isEncrypted) item.originalPath else File(vaultDir(context), item.vaultName).absolutePath
        LocalVideo(
            id = item.id,
            title = item.title,
            filePath = path,
            isEncrypted = item.isEncrypted,
            ivBase64 = item.ivBase64,
            isAudio = item.isAudio,
            folderName = "Private",
            sizeBytes = item.sizeBytes,
            displayName = item.originalName,
            isVertical = item.isVertical,
        )
    }

    private fun prefs(context: Context) = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)

    private fun indexFile(context: Context) = File(vaultDir(context), "index.json")

    private fun readIndex(context: Context): List<PrivateItem> {
        val f = indexFile(context)
        val stamp = if (f.exists()) f.lastModified() else 0L
        cachedIndex?.let { if (stamp == cachedStamp) return it }
        if (!f.exists()) {
            cachedIndex = emptyList()
            cachedStamp = 0L
            return emptyList()
        }
        val parsed = try {
            gson.fromJson<List<PrivateItem>>(f.readText(), object : TypeToken<List<PrivateItem>>() {}.type) ?: emptyList()
        } catch (_: Exception) {
            emptyList()
        }
        cachedIndex = parsed
        cachedStamp = stamp
        return parsed
    }

    private fun writeIndex(context: Context, items: List<PrivateItem>) {
        val target = indexFile(context)
        val tmp = File(target.parentFile, "index.json.tmp")
        tmp.writeText(gson.toJson(items))
        java.io.FileOutputStream(tmp, true).use { it.fd.sync() }
        if (target.exists()) target.delete()
        if (!tmp.renameTo(target)) {
            tmp.copyTo(target, overwrite = true)
            tmp.delete()
        }
        cachedIndex = items
        cachedStamp = target.lastModified()
    }

    private fun copyFile(src: File, dest: File): Boolean = try {
        src.inputStream().use { input -> dest.outputStream().use { output -> input.copyTo(output) } }
        dest.isFile
    } catch (_: Exception) {
        false
    }

    private fun copyUri(context: Context, uri: String, dest: File): Boolean = try {
        context.contentResolver.openInputStream(Uri.parse(uri))?.use { input ->
            dest.outputStream().use { output -> input.copyTo(output) }
        }
        dest.isFile && dest.length() > 0L
    } catch (_: Exception) {
        false
    }

    private fun removeSource(context: Context, src: File?, contentUri: String?): Boolean {
        if (src != null && src.exists()) {
            if (src.delete() || !src.exists()) {
                forgetMedia(context, src.absolutePath, contentUri)
                val uriGone = contentUri.isNullOrBlank() || !mediaExists(context, contentUri)
                return !src.exists() && uriGone
            }
        } else if (src == null || !src.exists()) {
            val deleted = deleteMedia(context, src?.absolutePath, contentUri)
            val fileGone = src == null || !src.exists()
            val uriGone = contentUri.isNullOrBlank() || !mediaExists(context, contentUri)
            return deleted && fileGone && uriGone
        }
        if (!contentUri.isNullOrBlank()) {
            deleteMedia(context, src?.absolutePath, contentUri)
        }
        val fileGone = src == null || !src.exists()
        val uriGone = contentUri.isNullOrBlank() || !mediaExists(context, contentUri)
        return fileGone && uriGone
    }

    private fun deleteMedia(context: Context, path: String?, contentUri: String?): Boolean {
        var ok = contentUri.isNullOrBlank()
        try {
            if (!contentUri.isNullOrBlank()) {
                ok = context.contentResolver.delete(Uri.parse(contentUri), null, null) > 0 || !mediaExists(context, contentUri)
            }
        } catch (_: Exception) {
            ok = false
        }
        if (!path.isNullOrBlank()) {
            try {
                context.contentResolver.delete(
                    MediaStore.Files.getContentUri("external"),
                    MediaStore.MediaColumns.DATA + "=?",
                    arrayOf(path),
                )
            } catch (_: Exception) {
            }
            scan(context, path)
        }
        return ok
    }

    private fun mediaExists(context: Context, uri: String): Boolean = try {
        context.contentResolver.query(Uri.parse(uri), arrayOf(MediaStore.MediaColumns._ID), null, null, null)?.use { it.moveToFirst() } == true
    } catch (_: Exception) {
        false
    }

    private fun forgetMedia(context: Context, path: String?, contentUri: String?) {
        try {
            if (!contentUri.isNullOrBlank()) context.contentResolver.delete(Uri.parse(contentUri), null, null)
        } catch (_: Exception) {
        }
        if (!path.isNullOrBlank()) {
            try {
                context.contentResolver.delete(
                    MediaStore.Files.getContentUri("external"),
                    MediaStore.MediaColumns.DATA + "=?",
                    arrayOf(path),
                )
            } catch (_: Exception) {
            }
            scan(context, path)
        }
    }

    private fun scan(context: Context, path: String) {
        try {
            MediaScannerConnection.scanFile(context, arrayOf(path), null, null)
        } catch (_: Exception) {
        }
    }
}
