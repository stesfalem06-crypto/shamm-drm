package com.shammapps.xama.data

import android.content.Context
import com.shammapps.xama.storage.LibraryPaths
import com.shammapps.xama.storage.XamaStorage
import java.io.File

/** Offline trailer folders the shop can fill over USB. */
object TrailerScan {
    fun roots(context: Context): List<File> {
        val out = LinkedHashMap<String, File>()
        fun add(file: File) { out.putIfAbsent(file.absolutePath, file) }
        add(File(XamaStorage.mediaDir(context), "trailers"))
        add(File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS), "Xama/Trailers"))
        add(File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_MOVIES), "Xama/Trailers"))
        for (root in XamaStorage.storageRoots(context)) {
            add(File(root, "Download/Xama/Trailers"))
            add(File(root, "Movies/Xama/Trailers"))
            add(File(root, "Android/media/com.shammapps.xama/trailers"))
        }
        return out.values.toList()
    }

    fun isTrailer(video: LocalVideo): Boolean {
        val folder = video.folderName
        val path = video.filePath.replace('\\', '/')
        return folder.equals("Trailers", true) ||
            folder.endsWith("/Trailers", true) ||
            path.contains("/Trailers/", true) ||
            path.contains("/trailers/", true)
    }

    fun load(context: Context): List<LocalVideo> {
        val out = ArrayList<LocalVideo>()
        for (dir in roots(context)) {
            val files = try { dir.listFiles() } catch (_: Exception) { null } ?: continue
            for (file in files) {
                try {
                    if (!file.isFile || file.length() <= 0L) continue
                    val name = file.name
                    val encrypted = name.endsWith(".shammvid", true)
                    if (!encrypted && !LibraryPaths.isVideoName(name)) continue
                    out += LocalVideo(
                        id = "trailer-" + file.absolutePath.hashCode().toString(16) + "-" + file.length(),
                        title = file.nameWithoutExtension.removeSuffix(".shammvid").removeSuffix(".Shammvid"),
                        filePath = file.absolutePath,
                        isEncrypted = encrypted,
                        folderName = "Trailers",
                        sizeBytes = file.length(),
                        displayName = name,
                        dateAddedSec = file.lastModified() / 1000,
                    )
                } catch (_: Exception) {
                }
            }
        }
        return out
    }
}
