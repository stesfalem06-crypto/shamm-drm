package com.shammapps.xama.data

import com.shammapps.xama.storage.LibraryPaths

/** Groups a copied protected package: `<id>.shammvid` plus its key and meta sidecars. */
object ProtectedPackage {
    data class Parts(
        val id: String,
        val folderKey: String,
        val videoName: String,
        val keyName: String,
        val metaName: String,
    )

    fun idOf(fileName: String): String {
        val ext = LibraryPaths.extensionOf(fileName)
        if (ext !in setOf("shammvid", "shammkey", "shammmeta", "shammthumb")) return ""
        return fileName.substringBeforeLast('.')
    }

    fun folderKey(relativePath: String?, parentPath: String?): String {
        val rel = relativePath?.replace('\\', '/')?.trim('/')?.lowercase().orEmpty()
        if (rel.isNotBlank()) return rel
        return parentPath?.replace('\\', '/')?.trimEnd('/')?.lowercase().orEmpty()
    }

    fun complete(ids: Collection<String>, names: Set<String>): Boolean {
        val lower = names.map { it.lowercase() }.toSet()
        return ids.any { id ->
            val base = id.lowercase()
            "$base.shammvid" in lower && "$base.shammkey" in lower && "$base.shammmeta" in lower
        }
    }

    fun parts(folderKey: String, id: String) = Parts(
        id = id,
        folderKey = folderKey,
        videoName = "$id.shammvid",
        keyName = "$id.shammkey",
        metaName = "$id.shammmeta",
    )

    const val SETTLE_MS = 3_000L

    /** v1 wrap is 60 bytes. A SHK2 key is 8 + 92 bytes per recipient. */
    fun keyLooksComplete(size: Long, header: ByteArray?): Boolean {
        if (size < 60L) return false
        if (header == null || header.size < 6) return size == 60L || size >= 100L
        val shk2 = header.size >= 4 &&
            header[0] == 'S'.code.toByte() && header[1] == 'H'.code.toByte() &&
            header[2] == 'K'.code.toByte() && header[3] == '2'.code.toByte()
        if (!shk2) return size == 60L
        if (header[4].toInt() != 2) return false
        val count = header[5].toInt() and 0xFF
        if (count !in 1..3) return false
        return size == 8L + count * 92L
    }

    /**
     * A package is ready only when the payload matches the size in metadata
     * (AES-CTR keeps the original length) and every required file has stopped growing.
     * Explorer may write `.shammmeta` before `.shammvid` has finished copying.
     */
    fun payloadReady(videoSize: Long, expectedSize: Long, newestMtimeMs: Long, nowMs: Long): Boolean {
        if (videoSize <= 0L) return false
        if (expectedSize > 0L && videoSize != expectedSize) return false
        if (newestMtimeMs > 0L && nowMs - newestMtimeMs < SETTLE_MS) return false
        return true
    }
}
