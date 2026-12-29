package com.shammapps.xama.sport

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.util.LruCache
import kotlin.math.abs

data class CrestStyle(
    val primary: Int,
    val secondary: Int,
    val trim: Int,
    val pattern: Int,
)

/** Offline club crests and league marks. Bitmaps are cached and drawn once. */
object SportCrest {
    const val SOLID = 0
    const val STRIPES = 1
    const val HALVES = 2
    const val SASH = 3

    private val known = mapOf(
        "arsenal" to CrestStyle(0xFFEF0107.toInt(), 0xFFFFFFFF.toInt(), 0xFF9C824A.toInt(), SOLID),
        "manchester city" to CrestStyle(0xFF6CABDD.toInt(), 0xFFFFFFFF.toInt(), 0xFF1C2C5B.toInt(), SOLID),
        "liverpool" to CrestStyle(0xFFC8102E.toInt(), 0xFFFFFFFF.toInt(), 0xFF00B2A9.toInt(), SOLID),
        "chelsea" to CrestStyle(0xFF034694.toInt(), 0xFFFFFFFF.toInt(), 0xFFDBA111.toInt(), SOLID),
        "manchester united" to CrestStyle(0xFFDA291C.toInt(), 0xFFFBE122.toInt(), 0xFF000000.toInt(), SOLID),
        "tottenham hotspur" to CrestStyle(0xFFFFFFFF.toInt(), 0xFF132257.toInt(), 0xFF132257.toInt(), SOLID),
        "newcastle united" to CrestStyle(0xFF241F20.toInt(), 0xFFFFFFFF.toInt(), 0xFF241F20.toInt(), STRIPES),
        "aston villa" to CrestStyle(0xFF670E36.toInt(), 0xFF95BFE5.toInt(), 0xFFFEBE10.toInt(), HALVES),
        "brighton & hove albion" to CrestStyle(0xFF0057B8.toInt(), 0xFFFFFFFF.toInt(), 0xFFFFCD00.toInt(), STRIPES),
        "real madrid" to CrestStyle(0xFFFFFFFF.toInt(), 0xFFFEBE10.toInt(), 0xFF00529F.toInt(), SOLID),
        "barcelona" to CrestStyle(0xFFA50044.toInt(), 0xFF004D98.toInt(), 0xFFEDBB00.toInt(), STRIPES),
        "atlético madrid" to CrestStyle(0xFFCB3524.toInt(), 0xFFFFFFFF.toInt(), 0xFF272E61.toInt(), STRIPES),
        "internazionale" to CrestStyle(0xFF010E80.toInt(), 0xFF000000.toInt(), 0xFFFFFFFF.toInt(), STRIPES),
        "ac milan" to CrestStyle(0xFFFB090B.toInt(), 0xFF000000.toInt(), 0xFFFFFFFF.toInt(), STRIPES),
        "juventus" to CrestStyle(0xFF000000.toInt(), 0xFFFFFFFF.toInt(), 0xFFFFFFFF.toInt(), STRIPES),
        "napoli" to CrestStyle(0xFF12A0D7.toInt(), 0xFFFFFFFF.toInt(), 0xFF003C82.toInt(), SOLID),
        "bayern munich" to CrestStyle(0xFFDC052D.toInt(), 0xFFFFFFFF.toInt(), 0xFF0066B2.toInt(), SOLID),
        "borussia dortmund" to CrestStyle(0xFFFDE100.toInt(), 0xFF000000.toInt(), 0xFF000000.toInt(), SOLID),
        "bayer leverkusen" to CrestStyle(0xFFE32221.toInt(), 0xFF000000.toInt(), 0xFFFFFFFF.toInt(), SOLID),
        "paris saint-germain" to CrestStyle(0xFF004170.toInt(), 0xFFDA291C.toInt(), 0xFFFFFFFF.toInt(), SASH),
        "marseille" to CrestStyle(0xFF2FAEE0.toInt(), 0xFFFFFFFF.toInt(), 0xFF1B3C6E.toInt(), SOLID),
        "as monaco" to CrestStyle(0xFFE30613.toInt(), 0xFFFFFFFF.toInt(), 0xFFC5A572.toInt(), HALVES),
        "zamalek" to CrestStyle(0xFFFFFFFF.toInt(), 0xFFE30613.toInt(), 0xFF1D4E89.toInt(), SOLID),
        "al ahly" to CrestStyle(0xFFE30613.toInt(), 0xFFFFFFFF.toInt(), 0xFFC5A572.toInt(), SOLID),
        "mamelodi sundowns" to CrestStyle(0xFFFFD100.toInt(), 0xFF007A33.toInt(), 0xFF0033A0.toInt(), SOLID),
        "esperance sportive de tunis" to CrestStyle(0xFFFFD100.toInt(), 0xFFE30613.toInt(), 0xFF000000.toInt(), HALVES),
        "wydad" to CrestStyle(0xFFE30613.toInt(), 0xFFFFFFFF.toInt(), 0xFF000000.toInt(), SOLID),
    )

    fun canonical(club: String): String =
        club.substringBefore(" (").trim().lowercase()

    fun monogram(club: String): String {
        codes[canonical(club)]?.let { return it }
        val words = canonical(club).split(Regex("[^a-z0-9]+")).filter { it.isNotBlank() && it !in skip }
        val raw = when {
            words.isEmpty() -> "FC"
            words.size == 1 -> words[0].take(3)
            words.last() in setOf("city", "united", "town", "hotspur", "albion") -> words[0].take(3)
            words.size == 2 -> words[0].take(1) + words[1].take(2)
            else -> words.take(3).joinToString("") { it.take(1) }
        }
        return raw.uppercase().padEnd(2, 'X').take(3)
    }

    fun style(club: String): CrestStyle {
        known[canonical(club)]?.let { return it }
        val hash = abs(canonical(club).hashCode())
        val primary = palette[hash % palette.size]
        val secondary = palette[(hash / 7) % palette.size]
        return CrestStyle(primary, secondary, 0xFFE8F5C8.toInt(), hash % 4)
    }

    private val skip = setOf("fc", "cf", "sc", "afc", "as", "ac", "ssc", "the", "de", "club")
    private val codes = mapOf(
        "arsenal" to "ARS", "aston villa" to "AVL", "afc bournemouth" to "BOU", "brentford" to "BRE",
        "brighton & hove albion" to "BHA", "chelsea" to "CHE", "crystal palace" to "CRY", "everton" to "EVE",
        "fulham" to "FUL", "ipswich town" to "IPS", "leeds united" to "LEE", "liverpool" to "LIV",
        "manchester city" to "MCI", "manchester united" to "MUN", "newcastle united" to "NEW",
        "nottingham forest" to "NFO", "sunderland" to "SUN", "tottenham hotspur" to "TOT",
        "hull city" to "HUL", "coventry city" to "COV", "real madrid" to "RMA", "barcelona" to "BAR",
        "atlético madrid" to "ATM", "athletic club" to "ATH", "sevilla" to "SEV", "real sociedad" to "RSO",
        "villarreal" to "VIL", "real betis" to "BET", "valencia" to "VAL", "osasuna" to "OSA",
        "celta vigo" to "CEL", "getafe" to "GET", "rayo vallecano" to "RAY", "mallorca" to "MLL",
        "internazionale" to "INT", "ac milan" to "MIL", "juventus" to "JUV", "napoli" to "NAP",
        "as roma" to "ROM", "lazio" to "LAZ", "atalanta" to "ATA", "fiorentina" to "FIO",
        "bayern munich" to "BAY", "borussia dortmund" to "BVB", "bayer leverkusen" to "B04",
        "rb leipzig" to "RBL", "eintracht frankfurt" to "SGE", "vfb stuttgart" to "VFB",
        "paris saint-germain" to "PSG", "marseille" to "OM", "lyon" to "OL", "lille" to "LIL",
        "as monaco" to "ASM", "nice" to "NIC", "lens" to "RCL", "rennes" to "REN",
        "stade rennais" to "REN", "sporting cp" to "SCP", "fc porto" to "POR", "benfica" to "BEN",
        "al ahly" to "AHL", "zamalek" to "ZAM", "esperance sportive de tunis" to "EST",
        "mamelodi sundowns" to "SUN", "orlando pirates" to "ORL", "young africans" to "YNG",
        "wydad" to "WAC", "rsb berkane" to "BER", "pyramids fc" to "PYR",
    )
    private val palette = intArrayOf(
        0xFFB8F527.toInt(), 0xFF1B5E20.toInt(), 0xFF0D47A1.toInt(), 0xFFB71C1C.toInt(),
        0xFFF9A825.toInt(), 0xFF4A148C.toInt(), 0xFF00695C.toInt(), 0xFF37474F.toInt(),
    )
}

object SportBadges {
    private val cache = LruCache<String, Bitmap>(80)

    fun crest(context: Context, club: String, sizeDp: Int = 42): Bitmap {
        val px = (sizeDp * context.resources.displayMetrics.density).toInt().coerceAtLeast(48)
        val key = SportCrest.canonical(club) + "@" + px
        cache.get(key)?.let { return it }
        val bmp = Bitmap.createBitmap(px, px, Bitmap.Config.ARGB_8888)
        drawCrest(Canvas(bmp), SportCrest.style(club), SportCrest.monogram(club), px)
        cache.put(key, bmp)
        return bmp
    }

    fun leagueMark(context: Context, league: String, sizeDp: Int = 22): Bitmap {
        val px = (sizeDp * context.resources.displayMetrics.density).toInt().coerceAtLeast(28)
        val key = "lgdot:" + league + "@" + px
        cache.get(key)?.let { return it }
        val bmp = Bitmap.createBitmap(px, px, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        val paint = Paint(Paint.ANTI_ALIAS_FLAG)
        paint.color = 0xFFFFFFFF.toInt()
        canvas.drawCircle(px / 2f, px / 2f, px / 2f, paint)
        paint.color = leagueColor(league)
        canvas.drawCircle(px / 2f, px / 2f, px * 0.38f, paint)
        cache.put(key, bmp)
        return bmp
    }

    fun leagueShort(league: String): String = when (league) {
        "Premier League" -> "PL"
        "Champions League" -> "CL"
        "La Liga" -> "LL"
        "Serie A" -> "SA"
        "Bundesliga" -> "BL"
        "Ligue 1" -> "L1"
        "CAF" -> "CAF"
        "All" -> "ALL"
        else -> league.take(2).uppercase()
    }

    private fun leagueColor(league: String): Int = when (league) {
        "Premier League" -> 0xFF3D195B.toInt()
        "Champions League" -> 0xFF0E1E5B.toInt()
        "La Liga" -> 0xFFEE8707.toInt()
        "Serie A" -> 0xFF008FD7.toInt()
        "Bundesliga" -> 0xFFD20515.toInt()
        "Ligue 1" -> 0xFF091C3E.toInt()
        "CAF" -> 0xFFC4A35A.toInt()
        else -> 0xFFC4FF2B.toInt()
    }

    private fun drawCrest(canvas: Canvas, style: CrestStyle, mono: String, px: Int) {
        val shield = Path().apply {
            moveTo(px * 0.50f, px * 0.04f)
            lineTo(px * 0.92f, px * 0.18f)
            lineTo(px * 0.92f, px * 0.52f)
            quadTo(px * 0.92f, px * 0.82f, px * 0.50f, px * 0.96f)
            quadTo(px * 0.08f, px * 0.82f, px * 0.08f, px * 0.52f)
            lineTo(px * 0.08f, px * 0.18f)
            close()
        }
        val fill = Paint(Paint.ANTI_ALIAS_FLAG)
        canvas.save()
        canvas.clipPath(shield)
        fill.color = style.primary
        canvas.drawRect(0f, 0f, px.toFloat(), px.toFloat(), fill)
        fill.color = style.secondary
        when (style.pattern) {
            SportCrest.STRIPES -> {
                val w = px / 6f
                var x = 0f
                var on = false
                while (x < px) {
                    if (on) canvas.drawRect(x, 0f, x + w, px.toFloat(), fill)
                    on = !on
                    x += w
                }
            }
            SportCrest.HALVES -> canvas.drawRect(px / 2f, 0f, px.toFloat(), px.toFloat(), fill)
            SportCrest.SASH -> {
                val sash = Path().apply {
                    moveTo(0f, px * 0.28f)
                    lineTo(px * 0.22f, 0f)
                    lineTo(px.toFloat(), px * 0.72f)
                    lineTo(px * 0.78f, px.toFloat())
                    close()
                }
                canvas.drawPath(sash, fill)
            }
        }
        canvas.restore()
        val stroke = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = style.trim
            this.style = Paint.Style.STROKE
            strokeWidth = px * 0.045f
        }
        canvas.drawPath(shield, stroke)
        val text = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = if (luma(style.primary) > 160) 0xFF101410.toInt() else 0xFFFFFFFF.toInt()
            textAlign = Paint.Align.CENTER
            textSize = px * 0.26f
            isFakeBoldText = true
        }
        canvas.drawText(mono, px / 2f, px * 0.58f, text)
    }

    private fun luma(color: Int): Int {
        val r = color shr 16 and 0xFF
        val g = color shr 8 and 0xFF
        val b = color and 0xFF
        return (r * 3 + g * 4 + b) / 8
    }
}
