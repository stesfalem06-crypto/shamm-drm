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

    /**
     * Expected finished key length, or 0 when the header does not say.
     * X Seller writes a 60-byte v1 wrap, or SHK2 with 1..3 recipients
     * (weekly pass and family group, including after a swap). The player
     * resolver uses the same limits. A longer stable key is still listed.
     */
    fun expectedKeySize(header: ByteArray?): Long {
        if (header == null || header.size < 6) return 0L
        val shk2 = header[0] == 'S'.code.toByte() && header[1] == 'H'.code.toByte() &&
            header[2] == 'K'.code.toByte() && header[3] == '2'.code.toByte()
        if (!shk2) return 60L
        if (header[4].toInt() != 2) return 0L
        val count = header[5].toInt() and 0xFF
        if (count !in 1..3) return 0L
        return 8L + count * 92L
    }

    fun keyStillCopying(size: Long, header: ByteArray?): Boolean {
        if (size < 60L) return true
        val expected = expectedKeySize(header)
        return expected > 0L && size < expected
    }

    /**
     * Wait while the payload is short of the size in metadata, or while a
     * trustworthy timestamp says the file was written in the last few seconds.
     * A future mtime is ignored: phone clocks and MTP copies from the PC are
     * often ahead, and size stability decides instead.
     */
    fun payloadReady(videoSize: Long, expectedSize: Long, newestMtimeMs: Long, nowMs: Long, stable: Boolean): Boolean {
        if (videoSize <= 0L) return false
        if (expectedSize > 0L && videoSize < expectedSize) return false
        if (newestMtimeMs > nowMs) return stable
        if (newestMtimeMs > 0L && nowMs - newestMtimeMs < SETTLE_MS) return false
        return true
    }

    fun quiet(newestMtimeMs: Long, nowMs: Long): Boolean {
        if (newestMtimeMs <= 0L || newestMtimeMs > nowMs) return false
        return nowMs - newestMtimeMs >= SETTLE_MS
    }
}
