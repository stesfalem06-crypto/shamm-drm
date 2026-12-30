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
}
