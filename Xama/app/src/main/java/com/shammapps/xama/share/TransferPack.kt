package com.shammapps.xama.share

import java.io.File

/** Folder packaging for offline transfers. No Android types, so it can be unit-tested. */
object TransferPack {
    const val RECEIVE_ROOT = "Download/XPlayer"

    private val BLOCKED = setOf("shammvid", "shammkey", "shammthumb", "shammmeta")

    fun safeSegment(name: String): String =
        name.replace(Regex("[\\\\/:*?\"<>|\\u0000]"), "_").trim().ifBlank { "XPlayer" }.take(80)

    fun isShareableName(name: String): Boolean {
        val ext = name.substringAfterLast('.', "").lowercase()
        return ext.isNotBlank() && ext !in BLOCKED
    }

    fun relativePath(folderName: String, fileName: String): String {
        val folder = safeSegment(folderName.ifBlank { "XPlayer" })
        val file = safeSegment(File(fileName).name.ifBlank { "file" })
        return "$folder/$file"
    }

    /** Receiver path under [receiveRoot], keeping the sender folder name. */
    fun destPath(receiveRoot: String, relative: String): String {
        val parts = relative.replace('\\', '/').split('/').filter { it.isNotBlank() && it != "." && it != ".." }
        val safe = if (parts.isEmpty()) listOf("XPlayer", "file") else parts.map { safeSegment(it) }
        return receiveRoot.trimEnd('/') + "/" + safe.joinToString("/")
    }

    fun uniquePath(desired: String, taken: Set<String>): String {
        if (desired !in taken) return desired
        val slash = desired.lastIndexOf('/')
        val dir = if (slash >= 0) desired.substring(0, slash + 1) else ""
        val name = if (slash >= 0) desired.substring(slash + 1) else desired
        val dot = name.lastIndexOf('.')
        val base = if (dot > 0) name.substring(0, dot) else name
        val ext = if (dot > 0) name.substring(dot) else ""
        var n = 2
        while (true) {
            val candidate = "$dir$base ($n)$ext"
            if (candidate !in taken) return candidate
            n++
        }
    }
}
