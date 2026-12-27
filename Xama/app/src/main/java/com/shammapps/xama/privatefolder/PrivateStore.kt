package com.shammapps.xama.privatefolder

import android.content.Context
import android.media.MediaScannerConnection
import android.net.Uri
import android.os.Environment
import android.provider.MediaStore
import com.google.gson.Gson
import com.google.gson.reflect.TypeToken
import com.shammapps.xama.data.LocalVideo
import java.io.File

/** Offline PIN + private vault. Protected packages are hidden by id and are not moved. */
object PrivateStore {
    @Volatile var libraryDirty = false
    private const val PREFS = "xama_private"
    private val gson = Gson()
    private val lock = Any()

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
        val hiddenFiles = hidden.filter { !it.isEncrypted && it.originalName.isNotBlank() && it.sizeBytes > 0 }
            .map { it.originalName.lowercase() + ":" + it.sizeBytes }
            .toSet()
        val vault = vaultDir(context).absolutePath
        return list.filter { v ->
            if (v.id in hiddenIds) return@filter false
            if (PrivateVaultIndex.isVaultPath(v.filePath, vault)) return@filter false
            if (v.filePath.isNotBlank() && v.filePath in hiddenPaths) return@filter false
            val name = v.displayName.ifBlank { v.filePath.substringAfterLast('/') }
            if (name.isNotBlank() && v.sizeBytes > 0 && (name.lowercase() + ":" + v.sizeBytes) in hiddenFiles) {
                return@filter false
            }
            true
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
            !video.contentUri.isNullOrBlank() -> copyUri(context, video.contentUri, dest)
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
            val taken = destDir.list()?.toSet().orEmpty()
            val restoreFrom = item.originalPath.ifBlank { File(fallback, item.originalName).absolutePath }
            val destPath = PrivateVaultIndex.restorePath(
                restoreFrom,
                dirExists,
                fallback.absolutePath,
                taken,
            )
            val dest = File(destPath)
            dest.parentFile?.mkdirs()
            if (!copyFile(src, dest) || dest.length() != src.length()) {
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
        if (!f.exists()) return emptyList()
        return try {
            gson.fromJson(f.readText(), object : TypeToken<List<PrivateItem>>() {}.type) ?: emptyList()
        } catch (_: Exception) {
            emptyList()
        }
    }

    private fun writeIndex(context: Context, items: List<PrivateItem>) {
        indexFile(context).writeText(gson.toJson(items))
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
                return true
            }
        } else if (src == null || !src.exists()) {
            forgetMedia(context, src?.absolutePath, contentUri)
            return src == null || !src.exists()
        }
        if (!contentUri.isNullOrBlank()) {
            try {
                context.contentResolver.delete(Uri.parse(contentUri), null, null)
            } catch (_: Exception) {
            }
        }
        return !src.exists()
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
