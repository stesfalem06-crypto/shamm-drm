package com.shammapps.xama.sport

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Shader
import android.util.LruCache
import java.util.Locale

data class SportStoryArt(
    val home: String,
    val away: String,
    val score: String,
    val league: String,
)

/** Offline news artwork drawn from club colours, crests, and any score in the story. */
object SportArt {
    private val cache = LruCache<String, Bitmap>(24)
    private val scoreRx = Regex("""(\d+)\s*[-–:]\s*(\d+)""")

    fun parse(title: String, body: String, league: String): SportStoryArt {
        val text = "$title $body"
        val lower = text.lowercase(Locale.US)
        val hits = ArrayList<Pair<Int, String>>()
        for (club in SportNames.knownClubs()) {
            val idx = lower.indexOf(club.lowercase(Locale.US))
            if (idx >= 0) hits += idx to club
        }
        for ((alias, club) in aliasHits(lower)) {
            val idx = lower.indexOf(alias)
            if (idx >= 0) hits += idx to club
        }
        val found = hits.sortedBy { it.first }.map { it.second }.distinct()
        val score = scoreRx.find(text)?.let { "${it.groupValues[1]} - ${it.groupValues[2]}" }.orEmpty()
        return SportStoryArt(found.getOrElse(0) { "" }, found.getOrElse(1) { "" }, score, league)
    }

    fun bitmap(context: Context, news: SportNews, packLeague: String, widthPx: Int, heightPx: Int, displayLeague: String = ""): Bitmap {
        val league = news.league.ifBlank { packLeague }
        val art = parse(news.title, news.body, displayLeague.ifBlank { league })
        val key = "${news.title}|$league|$displayLeague|$widthPx|$heightPx"
        cache.get(key)?.let { return it }
        val bmp = Bitmap.createBitmap(widthPx.coerceAtLeast(160), heightPx.coerceAtLeast(90), Bitmap.Config.ARGB_8888)
        draw(context, Canvas(bmp), art, bmp.width, bmp.height)
        cache.put(key, bmp)
        return bmp
    }

    private fun aliasHits(lower: String): List<Pair<String, String>> {
        val aliases = listOf(
            "man city" to "Manchester City",
            "man united" to "Manchester United",
            "palace" to "Crystal Palace",
            "arsenal" to "Arsenal",
            "chelsea" to "Chelsea",
            "barcelona" to "Barcelona",
            "real madrid" to "Real Madrid",
            "bayern" to "Bayern Munich",
            "coventry" to "Coventry City",
            "ipswich" to "Ipswich Town",
            "everton" to "Everton",
            "sunderland" to "Sunderland",
            "brentford" to "Brentford",
        )
        return aliases.filter { lower.contains(it.first) }
    }

    private fun draw(context: Context, canvas: Canvas, art: SportStoryArt, w: Int, h: Int) {
        val homeStyle = SportCrest.style(art.home.ifBlank { art.league.ifBlank { "Sport" } })
        val awayStyle = SportCrest.style(art.away.ifBlank { art.home.ifBlank { art.league } })
        val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        paint.shader = LinearGradient(
            0f, 0f, w.toFloat(), h.toFloat(),
            homeStyle.primary, awayStyle.primary, Shader.TileMode.CLAMP,
        )
        canvas.drawRect(0f, 0f, w.toFloat(), h.toFloat(), paint)
        paint.shader = null
        paint.color = 0x66000000
        canvas.drawRect(0f, 0f, w.toFloat(), h.toFloat(), paint)

        val crest = (h * 0.42f).toInt().coerceIn(48, 120)
        if (art.home.isNotBlank()) {
            val bmp = SportBadges.crest(context, art.home, 56)
            canvas.drawBitmap(bmp, null, RectF(w * 0.10f, h * 0.22f, w * 0.10f + crest, h * 0.22f + crest), paint)
        } else {
            val mark = SportBadges.leagueMark(context, art.league.ifBlank { "All" }, 56)
            canvas.drawBitmap(mark, null, RectF(w * 0.5f - crest / 2f, h * 0.22f, w * 0.5f + crest / 2f, h * 0.22f + crest), paint)
        }
        if (art.away.isNotBlank()) {
            val bmp = SportBadges.crest(context, art.away, 56)
            canvas.drawBitmap(bmp, null, RectF(w * 0.90f - crest, h * 0.22f, w * 0.90f, h * 0.22f + crest), paint)
        }
        val label = art.score.ifBlank { if (art.home.isNotBlank() && art.away.isNotBlank()) "VS" else art.league }
        paint.color = 0xFFFFFFFF.toInt()
        paint.textAlign = Paint.Align.CENTER
        paint.textSize = h * 0.20f
        paint.isFakeBoldText = true
        canvas.drawText(label, w / 2f, h * 0.58f, paint)
        paint.textSize = h * 0.09f
        paint.isFakeBoldText = false
        if (art.league.isNotBlank()) canvas.drawText(art.league, w / 2f, h * 0.86f, paint)
    }
}
