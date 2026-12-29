package com.shammapps.xama.sport

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RadialGradient
import android.graphics.RectF
import android.graphics.Shader
import android.util.LruCache
import java.util.Locale
import kotlin.math.abs

data class SportStoryArt(
    val home: String,
    val away: String,
    val score: String,
    val league: String,
)

/** Cheap offline news artwork: pitch lines, floodlights, and crests with a light backing. */
object SportArt {
    private val cache = LruCache<String, Bitmap>(28)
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

    fun bitmap(
        context: Context,
        news: SportNews,
        packLeague: String,
        widthPx: Int,
        heightPx: Int,
        displayLeague: String = "",
        compact: Boolean = false,
    ): Bitmap {
        val league = news.league.ifBlank { packLeague }
        val art = parse(news.title, news.body, displayLeague.ifBlank { league })
        val key = "${news.title}|$league|$displayLeague|$widthPx|$heightPx|$compact"
        cache.get(key)?.let { return it }
        val bmp = Bitmap.createBitmap(widthPx.coerceAtLeast(120), heightPx.coerceAtLeast(90), Bitmap.Config.ARGB_8888)
        draw(context, Canvas(bmp), art, bmp.width, bmp.height, compact || bmp.width < bmp.height * 1.25f, news.title)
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
            "forest" to "Nottingham Forest",
        )
        return aliases.filter { lower.contains(it.first) }
    }

    private fun draw(context: Context, canvas: Canvas, art: SportStoryArt, w: Int, h: Int, compact: Boolean, seed: String) {
        val homeStyle = SportCrest.style(art.home.ifBlank { art.league.ifBlank { "Sport" } })
        val awayStyle = SportCrest.style(art.away.ifBlank { art.home.ifBlank { art.league } })
        val radius = (if (compact) 18f else 22f) * (w / 320f).coerceAtLeast(0.7f)
        val clip = Path().apply { addRoundRect(RectF(0f, 0f, w.toFloat(), h.toFloat()), radius, radius, Path.Direction.CW) }
        canvas.save()
        canvas.clipPath(clip)

        val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        paint.shader = LinearGradient(0f, 0f, w.toFloat(), h.toFloat(), homeStyle.primary, awayStyle.primary, Shader.TileMode.CLAMP)
        canvas.drawRect(0f, 0f, w.toFloat(), h.toFloat(), paint)
        paint.shader = null
        paint.color = 0x55000000
        canvas.drawRect(0f, 0f, w.toFloat(), h.toFloat(), paint)

        val variant = abs(seed.hashCode()) % 3
        if (variant != 1) drawPitch(canvas, w, h, compact)
        if (variant != 0) drawFloodlights(canvas, w, h)

        if (compact) drawCompact(context, canvas, art, w, h)
        else drawWide(context, canvas, art, w, h)
        canvas.restore()
    }

    private fun drawPitch(canvas: Canvas, w: Int, h: Int, compact: Boolean) {
        val line = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = 0x33FFFFFF
            style = Paint.Style.STROKE
            strokeWidth = if (compact) 2f else 3f
        }
        canvas.drawRoundRect(RectF(w * 0.06f, h * 0.10f, w * 0.94f, h * 0.90f), 10f, 10f, line)
        canvas.drawLine(w / 2f, h * 0.10f, w / 2f, h * 0.90f, line)
        canvas.drawCircle(w / 2f, h / 2f, h * 0.16f, line)
        canvas.drawRect(w * 0.06f, h * 0.32f, w * 0.18f, h * 0.68f, line)
        canvas.drawRect(w * 0.82f, h * 0.32f, w * 0.94f, h * 0.68f, line)
    }

    private fun drawFloodlights(canvas: Canvas, w: Int, h: Int) {
        val glow = Paint(Paint.ANTI_ALIAS_FLAG)
        glow.shader = RadialGradient(w * 0.12f, 0f, h * 0.85f, 0x55FFFFFF, 0x00FFFFFF, Shader.TileMode.CLAMP)
        canvas.drawCircle(w * 0.12f, 0f, h * 0.85f, glow)
        glow.shader = RadialGradient(w * 0.88f, 0f, h * 0.85f, 0x44FFFFFF, 0x00FFFFFF, Shader.TileMode.CLAMP)
        canvas.drawCircle(w * 0.88f, 0f, h * 0.85f, glow)
    }

    private fun drawWide(context: Context, canvas: Canvas, art: SportStoryArt, w: Int, h: Int) {
        val crest = (h * 0.46f).toInt().coerceIn(56, 128)
        if (art.home.isNotBlank()) drawCrestBadge(context, canvas, art.home, w * 0.18f, h * 0.48f, crest)
        else drawLeagueBadge(context, canvas, art.league, w / 2f, h * 0.46f, crest)
        if (art.away.isNotBlank()) drawCrestBadge(context, canvas, art.away, w * 0.82f, h * 0.48f, crest)
        val label = art.score.ifBlank { if (art.home.isNotBlank() && art.away.isNotBlank()) "VS" else "" }
        if (label.isNotBlank()) drawScorePill(canvas, label, w / 2f, h * 0.50f, h * 0.16f)
    }

    private fun drawCompact(context: Context, canvas: Canvas, art: SportStoryArt, w: Int, h: Int) {
        val crest = (h * 0.34f).toInt().coerceIn(36, 72)
        val cy = h * 0.38f
        if (art.home.isNotBlank() && art.away.isNotBlank()) {
            drawCrestBadge(context, canvas, art.home, w * 0.28f, cy, crest)
            drawCrestBadge(context, canvas, art.away, w * 0.72f, cy, crest)
        } else if (art.home.isNotBlank()) {
            drawCrestBadge(context, canvas, art.home, w / 2f, cy, crest)
        } else {
            drawLeagueBadge(context, canvas, art.league, w / 2f, cy, crest)
        }
        val label = art.score.ifBlank { if (art.home.isNotBlank() && art.away.isNotBlank()) "VS" else "" }
        if (label.isNotBlank()) drawScorePill(canvas, label, w / 2f, h * 0.78f, h * 0.13f)
    }

    private fun drawCrestBadge(context: Context, canvas: Canvas, club: String, cx: Float, cy: Float, size: Int) {
        val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        paint.color = 0xF2FFFFFF.toInt()
        canvas.drawCircle(cx, cy, size * 0.58f, paint)
        paint.style = Paint.Style.STROKE
        paint.strokeWidth = size * 0.045f
        paint.color = 0x66FFFFFF
        canvas.drawCircle(cx, cy, size * 0.58f, paint)
        val bmp = SportBadges.crest(context, club, 56)
        val half = size / 2f
        canvas.drawBitmap(bmp, null, RectF(cx - half, cy - half, cx + half, cy + half), Paint(Paint.ANTI_ALIAS_FLAG))
    }

    private fun drawLeagueBadge(context: Context, canvas: Canvas, league: String, cx: Float, cy: Float, size: Int) {
        val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        paint.color = 0xF2FFFFFF.toInt()
        canvas.drawCircle(cx, cy, size * 0.42f, paint)
        val mark = SportBadges.leagueMark(context, league.ifBlank { "All" }, 28)
        val half = size * 0.28f
        canvas.drawBitmap(mark, null, RectF(cx - half, cy - half, cx + half, cy + half), paint)
    }

    private fun drawScorePill(canvas: Canvas, label: String, cx: Float, cy: Float, textSize: Float) {
        val text = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = 0xFFFFFFFF.toInt()
            textAlign = Paint.Align.CENTER
            this.textSize = textSize
            isFakeBoldText = true
        }
        val width = text.measureText(label) + textSize * 1.1f
        val height = textSize * 1.45f
        val pill = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = 0xCC101410.toInt() }
        canvas.drawRoundRect(RectF(cx - width / 2f, cy - height / 2f, cx + width / 2f, cy + height / 2f), height / 2f, height / 2f, pill)
        canvas.drawText(label, cx, cy - (text.descent() + text.ascent()) / 2f, text)
    }
}
