package com.shammapps.xama.crypto

import android.content.Context
import android.os.Environment
import com.shammapps.xama.security.DeviceFingerprint
import java.io.File

class ShammKeyResolver(private val context: Context) {

    data class ResolvedVideo(
        val videoFile: File,
        val contentKey: ByteArray,
        val iv: ByteArray,
        val contentUri: String? = null,
    )

    /** True when this phone can unwrap [keyBytes]. Does not return the content key. */
    fun unwrapsOnThisPhone(keyBytes: ByteArray): Boolean {
        val fingerprint = DeviceFingerprint.compute(context)
        val wrapped = selectWrap(keyBytes, fingerprint) ?: run {
            fingerprint.fill(0)
            return false
        }
        val deviceKey = ByteArray(NativeCrypto.KEY_LEN)
        val contentKey = ByteArray(NativeCrypto.KEY_LEN)
        return try {
            val rc1 = NativeCrypto.shamm_derive_device_key(
                fingerprint, fingerprint.size, deviceKey, NativeCrypto.KEY_LEN
            )
            if (rc1 != 0) return false
            val rc2 = NativeCrypto.shamm_unwrap_key(
                wrapped, wrapped.size, deviceKey, NativeCrypto.KEY_LEN, contentKey, NativeCrypto.KEY_LEN
            )
            rc2 == 0
        } catch (_: Throwable) {
            false
        } finally {
            NativeCrypto.shamm_wipe(deviceKey, NativeCrypto.KEY_LEN)
            NativeCrypto.shamm_wipe(contentKey, NativeCrypto.KEY_LEN)
            deviceKey.fill(0)
            contentKey.fill(0)
            fingerprint.fill(0)
            wrapped.fill(0)
        }
    }

    fun resolve(videoId: String, ivBase64: String, hintPath: String = "", contentUri: String? = null): ResolvedVideo? {
        val located = locate(videoId, hintPath, contentUri) ?: return null
        val videoFile = located.first
        val keyFile = located.second
        if (!keyFile.exists() && located.third == null) return null
        val fileBytes = when {
            keyFile.isFile -> keyFile.readBytes()
            !located.third.isNullOrBlank() && located.third!!.startsWith("content:") -> readUri(located.third!!) ?: return null
            else -> return null
        }
        val fingerprint = DeviceFingerprint.compute(context)
        // docs/FAMILY_GROUP.md: v1 = raw 60-byte wrap; v2 "SHK2" = per-device wraps, pick ours (fail closed).
        val wrapped = selectWrap(fileBytes, fingerprint) ?: return null

        val deviceKey = ByteArray(NativeCrypto.KEY_LEN)
        val rc1 = NativeCrypto.shamm_derive_device_key(
            fingerprint, fingerprint.size, deviceKey, NativeCrypto.KEY_LEN
        )
        if (rc1 != 0) return null

        val contentKey = ByteArray(NativeCrypto.KEY_LEN)
        val rc2 = NativeCrypto.shamm_unwrap_key(
            wrapped, wrapped.size, deviceKey, NativeCrypto.KEY_LEN, contentKey, NativeCrypto.KEY_LEN
        )
        NativeCrypto.shamm_wipe(deviceKey, NativeCrypto.KEY_LEN)
        deviceKey.fill(0)
        fingerprint.fill(0)
        wrapped.fill(0)
        if (rc2 != 0) {
            contentKey.fill(0)
            return null
        }

        val ivText = ivBase64.ifBlank { readMetaIv(videoFile, videoId) }
        if (ivText.isBlank()) return null
        val iv = android.util.Base64.decode(ivText, android.util.Base64.DEFAULT)
        return ResolvedVideo(videoFile, contentKey, iv, contentUri)
    }

    private fun locate(videoId: String, hintPath: String, contentUri: String?): Triple<File, File, String?>? {
        val dirs = ArrayList<File>()
        if (hintPath.isNotBlank()) File(hintPath).parentFile?.let { dirs.add(it) }
        com.shammapps.xama.data.LibraryCache.items.firstOrNull { it.id == videoId && it.filePath.isNotBlank() }
            ?.filePath?.let { File(it).parentFile?.let { parent -> dirs.add(parent) } }
        dirs.addAll(incomingDirs(context))
        val unique = dirs.distinctBy { it.absolutePath }
        val video = unique.map { File(it, "$videoId.shammvid") }.firstOrNull { it.isFile }
            ?: hintPath.takeIf { it.isNotBlank() }?.let { File(it) }?.takeIf { it.isFile }
        // 0.5.21 could play when the video and key landed in different incoming folders.
        val key = unique.map { File(it, "$videoId.shammkey") }.firstOrNull { it.isFile }
            ?: video?.parentFile?.let { File(it, "$videoId.shammkey") }?.takeIf { it.isFile }
        if (video != null && key != null) return Triple(video, key, contentUri)
        if (!contentUri.isNullOrBlank()) {
            val keyUri = sidecarUri(contentUri, "$videoId.shammkey")
            if (keyUri != null) return Triple(video ?: File(hintPath.ifBlank { "$videoId.shammvid" }), File(keyUri), keyUri)
        }
        return null
    }

    private fun readMetaIv(videoFile: File, videoId: String): String {
        val meta = File(videoFile.parentFile, "$videoId.shammmeta")
        if (!meta.isFile) return ""
        return try {
            org.json.JSONObject(meta.readText()).optString("IvBase64")
        } catch (_: Exception) {
            ""
        }
    }

    private fun sidecarUri(videoUri: String, name: String): String? {
        return try {
            val uri = android.net.Uri.parse(videoUri)
            val projection = arrayOf(android.provider.MediaStore.MediaColumns.RELATIVE_PATH, android.provider.MediaStore.MediaColumns.VOLUME_NAME)
            context.contentResolver.query(uri, projection, null, null, null)?.use { c ->
                if (!c.moveToFirst()) return null
                val rel = c.getString(0) ?: return null
                val vol = c.getString(1) ?: "external"
                val collection = android.provider.MediaStore.Files.getContentUri(vol)
                context.contentResolver.query(
                    collection,
                    arrayOf(android.provider.MediaStore.MediaColumns._ID),
                    "${android.provider.MediaStore.MediaColumns.RELATIVE_PATH}=? AND ${android.provider.MediaStore.MediaColumns.DISPLAY_NAME}=?",
                    arrayOf(rel, name),
                    null,
                )?.use { found ->
                    if (!found.moveToFirst()) null
                    else android.content.ContentUris.withAppendedId(collection, found.getLong(0)).toString()
                }
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun readUri(uri: String): ByteArray? = try {
        context.contentResolver.openInputStream(android.net.Uri.parse(uri))?.use { it.readBytes() }
    } catch (_: Exception) {
        null
    }

    companion object {
        private const val V1_LEN = 60
        private const val V2_HEADER = 8
        private const val V2_ENTRY = 92

        /** Returns the 60-byte wrap for [me] (32-byte fingerprint) or null (not licensed / unknown format). */
        fun selectWrap(file: ByteArray, me: ByteArray): ByteArray? {
            val isV2 = file.size >= V2_HEADER && file[0] == 'S'.code.toByte() && file[1] == 'H'.code.toByte() &&
                file[2] == 'K'.code.toByte() && file[3] == '2'.code.toByte()
            if (file.size == V1_LEN || !isV2) return file
            if (file[4].toInt() != 2) return null
            val count = file[5].toInt() and 0xFF
            if (count !in 1..3 || file.size < V2_HEADER + count * V2_ENTRY) return null
            for (i in 0 until count) {
                val off = V2_HEADER + i * V2_ENTRY
                if (me.size == 32 && (0 until 32).all { file[off + it] == me[it] }) {
                    return file.copyOfRange(off + 32, off + V2_ENTRY)
                }
            }
            return null
        }

        /** Recipient deviceIds (lowercase hex) of a v2 key, or null for v1/unknown. */
        fun recipients(file: ByteArray): List<String>? {
            if (file.size < V2_HEADER || String(file, 0, 4, Charsets.US_ASCII) != "SHK2" || file[4].toInt() != 2) return null
            val count = file[5].toInt() and 0xFF
            if (file.size < V2_HEADER + count * V2_ENTRY) return null
            return (0 until count).map { i ->
                val off = V2_HEADER + i * V2_ENTRY
                (0 until 32).joinToString("") { "%02x".format(file[off + it]) }
            }
        }

        fun incomingDirs(context: Context): List<File> {
            val out = ArrayList<File>()
            context.getExternalFilesDir(null)?.let { out.add(File(it, "incoming")) }
            try {
                val pub = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
                out.add(File(pub, "XamaIncoming"))
            } catch (_: Exception) {}
            out.add(File("/sdcard/Download/XamaIncoming"))
            out.add(File("/storage/emulated/0/Download/XamaIncoming"))
            return out.distinctBy { it.absolutePath }
        }
    }
}
