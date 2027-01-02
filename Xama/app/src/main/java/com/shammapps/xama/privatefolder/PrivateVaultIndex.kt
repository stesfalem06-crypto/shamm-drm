package com.shammapps.xama.privatefolder

/** One hidden item. Plain files live in the vault; protected items stay in place and are hidden by id. */
data class PrivateItem(
    val id: String,
    val title: String,
    val originalPath: String,
    val originalName: String,
    val vaultName: String,
    val isAudio: Boolean,
    val isEncrypted: Boolean,
    val ivBase64: String? = null,
    val sizeBytes: Long = 0L,
    val isVertical: Boolean = false,
    val hidden: Boolean = true,
)

object PrivateVaultIndex {
    fun uniqueName(desired: String, existing: Set<String>): String {
        if (desired !in existing) return desired
        val dot = desired.lastIndexOf('.')
        val base = if (dot > 0) desired.substring(0, dot) else desired
        val ext = if (dot > 0) desired.substring(dot) else ""
        var n = 2
        while (true) {
            val candidate = "$base ($n)$ext"
            if (candidate !in existing) return candidate
            n++
        }
    }

    /** Prefer the original folder; if it is gone, restore into [fallbackDir]. */
    fun restorePath(originalPath: String, originalDirExists: Boolean, fallbackDir: String, takenNames: Set<String>): String {
        val name = originalPath.replace('\\', '/').substringAfterLast('/').ifBlank { "restored" }
        val dir = if (originalDirExists) {
            originalPath.replace('\\', '/').substringBeforeLast('/', fallbackDir)
        } else fallbackDir.trimEnd('/')
        val unique = uniqueName(name, takenNames)
        return "$dir/$unique"
    }

    fun isVaultPath(path: String, vaultDir: String): Boolean {
        if (path.isBlank() || vaultDir.isBlank()) return false
        val p = path.replace('\\', '/')
        val v = vaultDir.replace('\\', '/').trimEnd('/')
        return p == v || p.startsWith("$v/")
    }
}
