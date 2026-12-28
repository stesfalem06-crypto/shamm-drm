package com.shammapps.xama.sport

import android.content.Context
import com.google.gson.Gson
import com.shammapps.xama.storage.XamaStorage
import java.io.File

data class SportFixture(
    val id: String = "",
    val home: String = "",
    val away: String = "",
    val kickoff: String = "",
    val score: String = "",
    val status: String = "",
    val league: String = "",
)

data class SportClip(val title: String = "", val file: String = "", val league: String = "", val image: String = "")
data class SportNews(val title: String = "", val body: String = "", val date: String = "", val league: String = "", val image: String = "")
data class SportStat(
    val player: String = "",
    val team: String = "",
    val league: String = "",
    val goals: Int = 0,
    val assists: Int = 0,
    val appearances: Int = 0,
    val rating: Double = 0.0,
    val image: String = "",
)
data class SportRow(
    val pos: Int = 0,
    val team: String = "",
    val p: Int = 0,
    val w: Int = 0,
    val d: Int = 0,
    val l: Int = 0,
    val gd: Int = 0,
    val pts: Int = 0,
    val league: String = "",
)

/** Leagues the Sport page can filter. Chips show All plus every league present in the pack. */
object SportLeagues {
    val known = listOf(
        "Premier League",
        "Champions League",
        "La Liga",
        "Serie A",
        "Bundesliga",
        "Ligue 1",
        "CAF",
        "International",
    )

    fun present(pack: SportPack): List<String> {
        val found = LinkedHashSet<String>()
        fun add(name: String) { if (name.isNotBlank()) found.add(name) }
        pack.fixtures.forEach { add(it.league) }
        pack.highlights.forEach { add(it.league) }
        pack.reels.forEach { add(it.league) }
        pack.news.forEach { add(it.league) }
        pack.stats.forEach { add(it.league) }
        pack.table.forEach { add(it.league) }
        pack.predictions.forEach { add(it.league) }
        if (found.isEmpty() && pack.league.isNotBlank()) add(pack.league)
        val ordered = known.filter { it in found } + found.filter { it !in known }
        return ordered
    }

    fun matches(itemLeague: String, selected: String, packLeague: String): Boolean {
        if (selected == "All" || selected.isBlank()) return true
        val league = itemLeague.ifBlank { packLeague }
        return league.equals(selected, ignoreCase = true)
    }
}

data class SportPack(
    val format: String = "xama-sport",
    val version: Int = 1,
    val sample: Boolean = false,
    val league: String = "",
    val fixtures: List<SportFixture> = emptyList(),
    val highlights: List<SportClip> = emptyList(),
    val reels: List<SportClip> = emptyList(),
    val news: List<SportNews> = emptyList(),
    val stats: List<SportStat> = emptyList(),
    val table: List<SportRow> = emptyList(),
    val predictions: List<SportFixture> = emptyList(),
)

object SportStore {
    private val gson = Gson()

    fun enabled(context: Context): Boolean =
        context.getSharedPreferences("xama_ui", Context.MODE_PRIVATE).getBoolean("sport_page", false)

    fun setEnabled(context: Context, on: Boolean) {
        context.getSharedPreferences("xama_ui", Context.MODE_PRIVATE).edit().putBoolean("sport_page", on).apply()
    }

    fun packFiles(context: Context): List<File> = listOf(
        File(XamaStorage.mediaDir(context), "sport/sport-pack.json"),
        File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS), "Xama/Sport/sport-pack.json"),
    )

    fun load(context: Context): SportPack {
        for (file in packFiles(context)) {
            val parsed = read(file)
            if (parsed != null) return parsed.copy(sample = false)
        }
        return sample(context)
    }

    fun highlightDirs(context: Context): List<File> = listOf(
        File(XamaStorage.mediaDir(context), "sport/highlights"),
        File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS), "Xama/Sport/Highlights"),
    )

    fun reelDirs(context: Context): List<File> = listOf(
        File(XamaStorage.mediaDir(context), "sport/reels"),
        File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS), "Xama/Sport/Reels"),
    )

    fun imageFile(context: Context, name: String): File? {
        if (name.isBlank()) return null
        val dirs = listOf(
            File(XamaStorage.mediaDir(context), "sport/images"),
            File(XamaStorage.publicDir(android.os.Environment.DIRECTORY_DOWNLOADS), "Xama/Sport/images"),
        )
        for (dir in dirs) {
            val file = File(dir, name)
            if (file.isFile) return file
        }
        return null
    }

    fun clipFile(dirs: List<File>, name: String): File? {
        if (name.isBlank()) return null
        for (dir in dirs) {
            val file = File(dir, name)
            if (file.isFile) return file
        }
        return null
    }

    fun savePick(context: Context, fixtureId: String, pick: String) {
        context.getSharedPreferences("xama_sport", Context.MODE_PRIVATE).edit().putString(fixtureId, pick).apply()
    }

    fun pick(context: Context, fixtureId: String): String =
        context.getSharedPreferences("xama_sport", Context.MODE_PRIVATE).getString(fixtureId, "").orEmpty()

    private fun read(file: File): SportPack? = try {
        if (!file.isFile) null
        else gson.fromJson(file.readText(), SportPack::class.java)?.takeIf { it.format == "xama-sport" }
    } catch (_: Exception) {
        null
    }

    private fun sample(context: Context): SportPack = try {
        context.assets.open("sport-pack-sample.json").bufferedReader().use {
            gson.fromJson(it, SportPack::class.java)
        }.copy(sample = true)
    } catch (_: Exception) {
        SportPack(sample = true, league = "Sample league")
    }
}
