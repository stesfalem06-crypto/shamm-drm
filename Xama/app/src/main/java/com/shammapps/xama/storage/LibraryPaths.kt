package com.shammapps.xama.storage

/**
 * Path helpers for the library scanner. Kept free of Android framework types
 * so folder labels, skip rules and volume roots can be unit-tested on the JVM.
 */
object LibraryPaths {
    val VIDEO_EXTS = setOf(
        "mp4", "mkv", "mov", "webm", "avi", "3gp", "3gpp", "m4v", "ts", "flv",
        "mpg", "mpeg", "wmv", "m2ts", "mts", "ogv", "divx", "f4v", "asf", "vob",
    )
    val AUDIO_EXTS = setOf(
        "mp3", "m4a", "aac", "wav", "flac", "ogg", "opus", "wma", "aiff", "amr", "oga",
    )

    private val SKIP_DIR_NAMES = setOf(".thumbnails", ".Trash", "LOST.DIR")

    fun extensionOf(name: String): String =
        name.substringAfterLast('.', "").lowercase()

    fun isVideoName(name: String): Boolean = extensionOf(name) in VIDEO_EXTS

    fun isAudioName(name: String): Boolean = extensionOf(name) in AUDIO_EXTS

    fun isMediaName(name: String): Boolean = isVideoName(name) || isAudioName(name)

    fun isProtectedSidecar(name: String): Boolean {
        val ext = extensionOf(name)
        return ext == "shammvid" || ext == "shammkey" || ext == "shammmeta" || ext == "shammthumb"
    }

    /** True for junk / OS folders that never hold the user's videos. */
    fun shouldSkipDir(absolutePath: String, dirName: String): Boolean {
        if (dirName in SKIP_DIR_NAMES) return true
        if (dirName == "private_vault") return true
        val p = absolutePath.replace('\\', '/')
        if (p.endsWith("/Android/data") || p.contains("/Android/data/")) return true
        if (p.endsWith("/Android/obb") || p.contains("/Android/obb/")) return true
        return false
    }

    /**
     * App-private dirs look like `/storage/XXXX/Android/data/<pkg>/files`.
     * The volume root is the path before `/Android/`.
     */
    fun volumeRootFromAppDir(appDirPath: String): String? {
        val p = appDirPath.replace('\\', '/')
        val idx = p.indexOf("/Android/")
        return if (idx > 0) p.substring(0, idx) else null
    }

    fun isPrimaryStoragePath(path: String, primaryRoot: String): Boolean {
        val p = path.replace('\\', '/').trimEnd('/')
        val root = primaryRoot.replace('\\', '/').trimEnd('/')
        if (p == root || p.startsWith("$root/")) return true
        if (p == "/sdcard" || p.startsWith("/sdcard/")) return true
        if (p == "/storage/emulated/0" || p.startsWith("/storage/emulated/0/")) return true
        if (p == "/storage/self/primary" || p.startsWith("/storage/self/primary/")) return true
        return false
    }

    fun isSecondaryVolume(volumeName: String?): Boolean {
        if (volumeName.isNullOrBlank()) return false
        val v = volumeName.lowercase()
        return v != "external" && v != "external_primary"
    }

    /**
     * Folder chip shown in the Videos / Music tabs. Secondary volumes (SD card,
     * USB) keep the real folder name and add a prefix so two "Camera" folders
     * stay distinct.
     */
    fun folderLabel(
        filePath: String,
        relativePath: String?,
        bucket: String?,
        volumeName: String?,
        primaryRoot: String,
    ): String {
        val parent = when {
            filePath.isNotBlank() -> filePath.replace('\\', '/').trimEnd('/')
                .substringBeforeLast('/', "")
                .substringAfterLast('/')
            !relativePath.isNullOrBlank() -> relativePath.replace('\\', '/').trim('/')
                .substringAfterLast('/')
            else -> null
        }?.takeIf { it.isNotBlank() }
        val name = parent ?: bucket?.takeIf { it.isNotBlank() } ?: "Other"
        val onSecondary = when {
            filePath.isNotBlank() -> !isPrimaryStoragePath(filePath, primaryRoot)
            else -> isSecondaryVolume(volumeName)
        }
        return if (onSecondary) "SD card · $name" else name
    }
}
