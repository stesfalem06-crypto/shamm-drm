package com.shammapps.xama.data

import android.content.ContentUris
import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import com.google.gson.Gson
import com.shammapps.xama.storage.LibraryPaths
import com.shammapps.xama.storage.XamaStorage
import java.io.File

/** Finds protected packages that MediaStore has indexed, including copies in user folders. */
object ProtectedLibrary {
    private val gson = Gson()

    fun loadIndexed(context: Context): List<LocalVideo> {
        val rows = ArrayList<Row>()
        for (volume in volumes(context)) rows.addAll(query(context, volume))
        rows.addAll(commonFolderRows(context))
        return assemble(context, rows)
    }

    /** Folders a shop drag, paste, or Send commonly uses, including the SD card. */
    private fun commonFolderRows(context: Context): List<Row> {
        val roots = ArrayList<File>()
        try { roots.addAll(XamaStorage.storageRoots(context)) } catch (_: Exception) {}
        if (roots.isEmpty()) roots.add(XamaStorage.root())
        val names = listOf("", "Download", "Movies", "Music", "Documents", "Download/XamaIncoming", "Download/Xama")
        val files = ArrayList<File>()
        for (root in roots) {
            for (name in names) {
                val dir = if (name.isBlank()) root else File(root, name)
                collectPackages(dir, files, depth = if (name.isBlank()) 4 else 6)
            }
        }
        return files.map { file ->
            Row(0L, file.name, file.absolutePath, null, "", file.length(), file.lastModified() / 1000, null)
        }
    }

    private fun collectPackages(dir: File, out: MutableList<File>, depth: Int) {
        if (depth < 0 || !dir.isDirectory) return
        val children = try { dir.listFiles() } catch (_: Exception) { null } ?: return
        for (child in children) {
            if (child.isFile && LibraryPaths.isProtectedSidecar(child.name)) out.add(child)
            else if (child.isDirectory && depth > 0 && !LibraryPaths.shouldSkipDir(child.absolutePath, child.name)) {
                collectPackages(child, out, depth - 1)
            }
        }
    }

    fun fromWalk(context: Context, files: List<File>): List<LocalVideo> {
        val rows = files.mapNotNull { file ->
            val id = ProtectedPackage.idOf(file.name)
            if (id.isBlank()) null
            else Row(
                id = 0L,
                name = file.name,
                path = file.absolutePath,
                relative = null,
                volume = "",
                size = file.length(),
                date = file.lastModified() / 1000,
                uri = null,
            )
        }
        return assemble(context, rows)
    }

    private data class Row(
        val id: Long,
        val name: String,
        val path: String,
        val relative: String?,
        val volume: String,
        val size: Long,
        val date: Long,
        val uri: String?,
    )

    private fun assemble(context: Context, rows: List<Row>): List<LocalVideo> {
        val groups = LinkedHashMap<String, MutableMap<String, Row>>()
        for (row in rows) {
            val id = ProtectedPackage.idOf(row.name)
            if (id.isBlank()) continue
            val folder = ProtectedPackage.folderKey(row.relative, row.path.substringBeforeLast('/', ""))
            val key = folder + "|" + id.lowercase()
            groups.getOrPut(key) { LinkedHashMap() }[row.name.lowercase()] = row
        }
        val primary = try { XamaStorage.root().absolutePath } catch (_: Exception) { "" }
        val out = ArrayList<LocalVideo>()
        for ((_, parts) in groups) {
            val video = parts.values.firstOrNull { it.name.endsWith(".shammvid", true) } ?: continue
            val id = ProtectedPackage.idOf(video.name)
            val key = parts["$id.shammkey".lowercase()] ?: parts.values.firstOrNull { it.name.endsWith(".shammkey", true) }
            val metaRow = parts["$id.shammmeta".lowercase()] ?: parts.values.firstOrNull { it.name.endsWith(".shammmeta", true) }
            if (key == null || metaRow == null) {
                PackageSettle.defer(ProtectedPackage.idOf(video.name), changing = true)
                continue
            }
            val meta = readMeta(context, metaRow)
            if (meta == null) {
                PackageSettle.defer(ProtectedPackage.idOf(video.name), changing = true)
                continue
            }
            if (!ready(video, key, metaRow, meta)) continue
            val videoId = meta.VideoId.ifBlank { id }
            noteReceipt(context, videoId, key, video)
            val folder = LibraryPaths.folderLabel(video.path, video.relative, null, video.volume, primary)
            out.add(
                LocalVideo(
                    id = videoId,
                    title = meta.Title.ifBlank { meta.OriginalFileName.ifBlank { videoId } },
                    filePath = video.path,
                    isEncrypted = true,
                    ivBase64 = meta.IvBase64,
                    isVertical = meta.IsVertical,
                    contentUri = video.uri,
                    folderName = folder.ifBlank { "Protected" },
                    sizeBytes = video.size,
                    displayName = video.name,
                    dateAddedSec = video.date,
                    isPdf = meta.ContentType.equals("pdf", ignoreCase = true),
                    posterPath = posterBeside(video.path, videoId),
                )
            )
        }
        return out
    }

    private fun ready(video: Row, key: Row, metaRow: Row, meta: ShammMeta): Boolean {
        val videoFile = video.path.takeIf { it.isNotBlank() }?.let { File(it) }
        val keyFile = key.path.takeIf { it.isNotBlank() }?.let { File(it) }
        val metaFile = metaRow.path.takeIf { it.isNotBlank() }?.let { File(it) }
        val videoSize = videoFile?.takeIf { it.isFile }?.length() ?: video.size
        val keySize = keyFile?.takeIf { it.isFile }?.length() ?: key.size
        val metaSize = metaFile?.takeIf { it.isFile }?.length() ?: metaRow.size
        val newest = listOfNotNull(
            videoFile?.takeIf { it.isFile }?.lastModified(),
            keyFile?.takeIf { it.isFile }?.lastModified(),
            metaFile?.takeIf { it.isFile }?.lastModified(),
            video.date.takeIf { it > 0 }?.times(1000),
            key.date.takeIf { it > 0 }?.times(1000),
            metaRow.date.takeIf { it > 0 }?.times(1000),
        ).maxOrNull() ?: 0L
        val header = keyFile?.takeIf { it.isFile && it.canRead() }?.inputStream()?.use { input ->
            val buf = ByteArray(8)
            val n = input.read(buf)
            if (n > 0) buf.copyOf(n) else null
        }
        val folderId = ProtectedPackage.folderKey(video.relative, video.path.substringBeforeLast('/', "")) +
            "|" + ProtectedPackage.idOf(video.name).lowercase()
        val stable = PackageSettle.stable(folderId, videoSize, keySize, metaSize)
        val now = System.currentTimeMillis()
        val copying = !stable ||
            ProtectedPackage.keyStillCopying(keySize, header) ||
            (meta.OriginalSizeBytes > 0L && videoSize < meta.OriginalSizeBytes) ||
            !ProtectedPackage.payloadReady(videoSize, meta.OriginalSizeBytes, newest, now, stable)
        if (copying) {
            PackageSettle.defer(folderId, changing = !stable || !ProtectedPackage.quiet(newest, now))
            return false
        }
        return meta.VideoId.isNotBlank() || ProtectedPackage.idOf(video.name).isNotBlank()
    }

    private fun noteReceipt(context: Context, videoId: String, key: Row, video: Row) {
        try {
            val bytes = when {
                key.path.isNotBlank() && File(key.path).canRead() -> File(key.path).readBytes()
                !key.uri.isNullOrBlank() -> context.contentResolver.openInputStream(Uri.parse(key.uri))?.use { it.readBytes() }
                else -> null
            } ?: return
            val size = video.path.takeIf { it.isNotBlank() }?.let { File(it) }?.takeIf { it.isFile }?.length() ?: video.size
            ReceiptStore.note(context, videoId, bytes, size)
        } catch (_: Exception) {
        }
    }

    private fun posterBeside(videoPath: String, videoId: String): String? {
        if (videoPath.isBlank()) return null
        val poster = File(File(videoPath).parentFile, "$videoId.shammthumb")
        return poster.takeIf { it.isFile }?.absolutePath
    }

    private fun readMeta(context: Context, row: Row): ShammMeta? {
        return try {
            val text = when {
                row.path.isNotBlank() && File(row.path).canRead() -> File(row.path).readText()
                !row.uri.isNullOrBlank() -> context.contentResolver.openInputStream(Uri.parse(row.uri))?.bufferedReader()?.use { it.readText() }
                else -> null
            } ?: return null
            gson.fromJson(text, ShammMeta::class.java)
        } catch (_: Exception) {
            null
        }
    }

    private fun query(context: Context, volume: String): List<Row> {
        val collection = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            MediaStore.Files.getContentUri(volume)
        } else {
            MediaStore.Files.getContentUri("external")
        }
        val cols = arrayListOf(
            MediaStore.Files.FileColumns._ID,
            MediaStore.Files.FileColumns.DISPLAY_NAME,
            MediaStore.Files.FileColumns.SIZE,
            MediaStore.Files.FileColumns.DATE_ADDED,
            MediaStore.Files.FileColumns.DATA,
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            cols.add(MediaStore.Files.FileColumns.RELATIVE_PATH)
            cols.add(MediaStore.Files.FileColumns.VOLUME_NAME)
        }
        val selection = buildString {
            append("(")
            append("LOWER(${MediaStore.Files.FileColumns.DISPLAY_NAME}) LIKE ? OR ")
            append("LOWER(${MediaStore.Files.FileColumns.DISPLAY_NAME}) LIKE ? OR ")
            append("LOWER(${MediaStore.Files.FileColumns.DISPLAY_NAME}) LIKE ? OR ")
            append("LOWER(${MediaStore.Files.FileColumns.DISPLAY_NAME}) LIKE ?")
            append(")")
        }
        val args = arrayOf("%.shammvid", "%.shammkey", "%.shammmeta", "%.shammthumb")
        val out = ArrayList<Row>()
        try {
            context.contentResolver.query(collection, cols.toTypedArray(), selection, args, null)?.use { c ->
                val idCol = c.getColumnIndexOrThrow(MediaStore.Files.FileColumns._ID)
                val nameCol = c.getColumnIndexOrThrow(MediaStore.Files.FileColumns.DISPLAY_NAME)
                val sizeCol = c.getColumnIndex(MediaStore.Files.FileColumns.SIZE)
                val dateCol = c.getColumnIndex(MediaStore.Files.FileColumns.DATE_ADDED)
                val dataCol = c.getColumnIndex(MediaStore.Files.FileColumns.DATA)
                val relCol = c.getColumnIndex(MediaStore.Files.FileColumns.RELATIVE_PATH)
                val volCol = c.getColumnIndex(MediaStore.Files.FileColumns.VOLUME_NAME)
                while (c.moveToNext()) {
                    val name = c.getString(nameCol) ?: continue
                    val id = c.getLong(idCol)
                    out.add(
                        Row(
                            id = id,
                            name = name,
                            path = if (dataCol >= 0) c.getString(dataCol).orEmpty() else "",
                            relative = if (relCol >= 0) c.getString(relCol) else null,
                            volume = if (volCol >= 0) c.getString(volCol).orEmpty().ifBlank { volume } else volume,
                            size = if (sizeCol >= 0) c.getLong(sizeCol) else 0L,
                            date = if (dateCol >= 0) c.getLong(dateCol) else 0L,
                            uri = ContentUris.withAppendedId(collection, id).toString(),
                        )
                    )
                }
            }
        } catch (_: Exception) {
        }
        return out
    }

    private fun volumes(context: Context): List<String> {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            val names = try { MediaStore.getExternalVolumeNames(context).toList() } catch (_: Exception) { emptyList() }
            if (names.isNotEmpty()) return names
            return listOf(MediaStore.VOLUME_EXTERNAL)
        }
        return listOf("external")
    }
}
