package com.shammapps.xama.sport

import android.content.Context
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.storage.LibraryPaths
import com.shammapps.xama.storage.XamaStorage
import java.io.File

data class SportVideo(
    val title: String,
    val path: String,
    val uri: String?,
    val league: String,
    val kind: String,
)

/** Instant sport-video detection from folder names and filename tags. No media probing. */
object SportVideoScan {
    const val HIGHLIGHTS = "highlights"
    const val REELS = "reels"
    const val NEWS = "news"

    private val leagueTags = listOf(
        "[PL]" to "Premier League",
        "[UCL]" to "Champions League",
        "[LALIGA]" to "La Liga",
        "[SERIEA]" to "Serie A",
        "[BUNDESLIGA]" to "Bundesliga",
        "[LIGUE1]" to "Ligue 1",
        "[CAF]" to "CAF",
        "[INTL]" to "International",
    )

    fun classify(path: String, fileName: String): SportVideo? {
        val name = fileName.ifBlank { path.substringAfterLast('/') }
        if (!isVideoName(name)) return null
        val folder = folderKind(path)
        val tagged = tagKind(name)
        val kind = folder ?: tagged ?: return null
        val league = leagueFromPath(path, kind).ifBlank { leagueFromName(name) }
        return SportVideo(cleanTitle(name), path, null, league, kind)
    }

    fun cleanTitle(fileName: String): String {
        var title = fileName.substringBeforeLast('.')
        val tags = listOf("[SPORT-HL]", "[HL]", "[SPORT-REEL]", "[SREEL]", "[SPORT-NEWS]", "[SNEWS]") + leagueTags.map { it.first }
        for (tag in tags) title = title.replace(tag, " ", ignoreCase = true)
        return title.replace('_', ' ').replace('-', ' ').replace(Regex("\\s+"), " ").trim().ifBlank { fileName }
    }

    fun dedupe(items: List<SportVideo>): List<SportVideo> {
        val seen = HashSet<String>()
        val out = ArrayList<SportVideo>()
        for (item in items) {
            val key = item.path.ifBlank { item.uri.orEmpty() }.lowercase()
            if (key.isBlank() || !seen.add(key)) continue
            if (!item.uri.isNullOrBlank()) seen.add(item.uri.lowercase())
            out += item
        }
        return out
    }

    fun scan(context: Context, library: List<LocalVideo>): List<SportVideo> {
        val found = ArrayList<SportVideo>()
        for (video in library) {
            if (video.isAudio || video.isPdf) continue
            val name = video.displayName.ifBlank { video.filePath.substringAfterLast('/') }
            val hit = classify(video.filePath, name) ?: continue
            found += hit.copy(uri = video.contentUri, path = video.filePath.ifBlank { video.contentUri.orEmpty() })
        }
        for (root in folderRoots(context)) {
            walk(root.file, root.kind, root.league, found)
        }
        return dedupe(found)
    }

    private data class Root(val file: File, val kind: String, val league: String)

    private fun folderRoots(context: Context): List<Root> {
        val roots = ArrayList<Root>()
        fun add(dir: File, kind: String) { roots += Root(dir, kind, "") }
        add(File(XamaStorage.mediaDir(context), "sport/highlights"), HIGHLIGHTS)
        add(File(XamaStorage.mediaDir(context), "sport/reels"), REELS)
        add(File(XamaStorage.mediaDir(context), "sport/news"), NEWS)
        val download = XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS)
        add(File(download, "Xama/Sport/Highlights"), HIGHLIGHTS)
        add(File(download, "Xama/Sport/Reels"), REELS)
        add(File(download, "Xama/Sport/News"), NEWS)
        for (storage in XamaStorage.storageRoots(context)) {
            add(File(storage, "Download/Xama/Sport/Highlights"), HIGHLIGHTS)
            add(File(storage, "Download/Xama/Sport/Reels"), REELS)
            add(File(storage, "Download/Xama/Sport/News"), NEWS)
        }
        return roots
    }

    private fun walk(dir: File, kind: String, league: String, out: MutableList<SportVideo>) {
        val files = try { dir.listFiles() } catch (_: Exception) { null } ?: return
        for (file in files) {
            try {
                if (file.isDirectory) {
                    val childLeague = league.ifBlank { leagueName(file.name) }
                    walk(file, kind, childLeague, out)
                } else if (file.isFile && isVideoName(file.name)) {
                    out += SportVideo(cleanTitle(file.name), file.absolutePath, null, league.ifBlank { leagueFromName(file.name) }, kind)
                }
            } catch (_: Exception) {
            }
        }
    }

    private fun folderKind(path: String): String? {
        val p = path.replace('\\', '/').lowercase()
        return when {
            p.contains("/sport/highlights/") || p.endsWith("/sport/highlights") -> HIGHLIGHTS
            p.contains("/sport/reels/") || p.endsWith("/sport/reels") -> REELS
            p.contains("/sport/news/") || p.endsWith("/sport/news") -> NEWS
            else -> null
        }
    }

    private fun tagKind(name: String): String? {
        val n = name.uppercase()
        return when {
            "[SPORT-HL]" in n || "[HL]" in n -> HIGHLIGHTS
            "[SPORT-REEL]" in n || "[SREEL]" in n -> REELS
            "[SPORT-NEWS]" in n || "[SNEWS]" in n -> NEWS
            else -> null
        }
    }

    private fun leagueFromPath(path: String, kind: String): String {
        val parts = path.replace('\\', '/').split('/')
        val marker = when (kind) {
            HIGHLIGHTS -> "highlights"
            REELS -> "reels"
            else -> "news"
        }
        val idx = parts.indexOfLast { it.equals(marker, true) || it.equals(kind, true) }
        if (idx < 0 || idx + 1 >= parts.lastIndex) return ""
        return leagueName(parts[idx + 1])
    }

    private fun leagueFromName(name: String): String {
        val upper = name.uppercase()
        return leagueTags.firstOrNull { upper.contains(it.first) }?.second.orEmpty()
    }

    private fun leagueName(folder: String): String {
        val known = SportLeagues.known.firstOrNull { it.equals(folder, true) }
        if (known != null) return known
        return leagueTags.firstOrNull { it.second.equals(folder, true) }?.second.orEmpty()
    }

    private fun isVideoName(name: String): Boolean =
        LibraryPaths.isVideoName(name) || name.endsWith(".mp4", true) || name.endsWith(".mkv", true)
}
