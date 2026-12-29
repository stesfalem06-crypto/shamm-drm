package com.shammapps.xama.sport

import android.content.Context
import java.util.Locale

/** Sport page language. Canonical section and league keys stay English. */
object SportLang {
    const val EN = "en"
    const val TI = "ti"
    private const val PREFS = "xama_ui"
    private const val KEY = "sport_lang"

    @Volatile var overrideCode: String? = null

    fun code(context: Context): String {
        overrideCode?.let { return if (it == TI) TI else EN }
        val stored = try {
            context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(KEY, EN)
        } catch (_: Exception) {
            EN
        }
        return if (stored == TI) TI else EN
    }

    fun tigrinya(context: Context): Boolean = code(context) == TI

    fun set(context: Context, code: String) {
        val next = if (code == TI) TI else EN
        overrideCode = next
        try {
            val editor = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit()
            editor.putString(KEY, next)
            editor.apply()
        } catch (_: Exception) {
        }
    }

    fun t(context: Context, key: String): String = t(tigrinya(context), key)

    fun t(tigrinya: Boolean, key: String): String {
        val pair = strings[key] ?: return key
        return if (tigrinya) pair.second else pair.first
    }

    fun sectionLabel(context: Context, section: String): String = t(context, "section_$section")

    fun status(context: Context, status: String): String = status(tigrinya(context), status)

    fun status(tigrinya: Boolean, status: String): String = when (status.trim().lowercase(Locale.US)) {
        "full time", "ft" -> t(tigrinya, "full_time")
        "upcoming" -> t(tigrinya, "upcoming")
        else -> status
    }

    fun kickoff(context: Context, raw: String): String = kickoff(tigrinya(context), raw)

    fun kickoff(tigrinya: Boolean, raw: String): String {
        if (raw.isBlank()) return raw
        val parts = raw.trim().split(Regex("\\s+"))
        if (parts.size < 4) return raw
        if (!tigrinya) return "${parts[0]} ${parts[1]} ${parts[2]} · ${parts[3]}"
        val day = weekdays[parts[0]] ?: return raw
        val date = parts[1]
        val month = monthsShort[parts[2]] ?: return raw
        val time = parts[3]
        return "$day $date $month $time"
    }

    fun kickoffTime(raw: String): String {
        val parts = raw.trim().split(Regex("\\s+"))
        return if (parts.size >= 4) parts[3] else raw
    }

    fun kickoffDate(tigrinya: Boolean, raw: String): String {
        val parts = raw.trim().split(Regex("\\s+"))
        if (parts.size < 3) return raw
        if (!tigrinya) return "${parts[0]} ${parts[1]} ${parts[2]}"
        val day = weekdays[parts[0]] ?: return raw
        val month = monthsShort[parts[2]] ?: return raw
        return "$day ${parts[1]} $month"
    }

    fun newsDate(context: Context, raw: String): String = newsDate(tigrinya(context), raw)

    fun newsDate(tigrinya: Boolean, raw: String): String {
        if (raw.isBlank()) return raw
        val bits = raw.split("-")
        if (bits.size != 3) return raw
        val year = bits[0]
        val month = bits[1].toIntOrNull() ?: return raw
        val day = bits[2].toIntOrNull() ?: return raw
        val monthName = if (tigrinya) months.getOrNull(month - 1) else monthsEn.getOrNull(month - 1)
        monthName ?: return raw
        return "$day $monthName $year"
    }

    fun headline(news: SportNews, tigrinya: Boolean): String =
        if (tigrinya && news.titleTi.isNotBlank()) news.titleTi else news.title

    fun story(news: SportNews, tigrinya: Boolean): String =
        if (tigrinya && news.bodyTi.isNotBlank()) news.bodyTi else news.body

    fun matches(query: String, vararg parts: String): Boolean {
        if (query.isBlank()) return true
        val q = query.trim()
        return parts.any { part ->
            part.contains(q, ignoreCase = true) || SportNames.searchBlob(part).contains(q, ignoreCase = true)
        }
    }

    private val weekdays = mapOf(
        "Sun" to "ሰንበት",
        "Mon" to "ሰኑይ",
        "Tue" to "ሰሉስ",
        "Wed" to "ረቡዕ",
        "Thu" to "ሓሙስ",
        "Fri" to "ዓርቢ",
        "Sat" to "ቀዳም",
    )

    private val monthsShort = mapOf(
        "Jan" to "ጥሪ",
        "Feb" to "ለካቲት",
        "Mar" to "መጋቢት",
        "Apr" to "ሚያዝያ",
        "May" to "ግንቦት",
        "Jun" to "ሰነ",
        "Jul" to "ሓምለ",
        "Aug" to "ነሓሰ",
        "Sep" to "መስከረም",
        "Oct" to "ጥቅምቲ",
        "Nov" to "ሕዳር",
        "Dec" to "ታሕሳስ",
    )

    private val months = listOf(
        "ጥሪ", "ለካቲት", "መጋቢት", "ሚያዝያ", "ግንቦት", "ሰነ",
        "ሓምለ", "ነሓሰ", "መስከረም", "ጥቅምቲ", "ሕዳር", "ታሕሳስ",
    )

    private val monthsEn = listOf(
        "Jan", "Feb", "Mar", "Apr", "May", "Jun",
        "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
    )

    private val strings = mapOf(
        "sport" to ("Sport" to "ስፖርት"),
        "sport_page" to ("Sport page" to "ገጽ ስፖርት"),
        "on" to ("On" to "ክፉት"),
        "off" to ("Off" to "ዕጹው"),
        "search" to ("Search" to "ድለ"),
        "sample_pack" to ("Sample offline pack" to "ናይ ኣብነት ኦፍላይን ጥርናፈ"),
        "offline_pack" to ("Offline sport pack" to "ኦፍላይን ጥርናፈ ስፖርት"),
        "section_Fixtures" to ("Matches" to "ጸወታታት"),
        "section_Highlights" to ("Highlights" to "ሃይላይት"),
        "section_Reels" to ("Reels" to "ሪልስ"),
        "section_News" to ("News" to "ዜና"),
        "section_Stats" to ("Stats" to "ኣሃዛት"),
        "section_Table" to ("Table" to "ሰንጠረዥ"),
        "featured" to ("Featured" to "ቀንዲ ጸወታታት"),
        "schedule" to ("Match schedule" to "መደብ ጸወታ"),
        "full_time" to ("Full time" to "ሙሉእ ግዜ"),
        "upcoming" to ("Upcoming" to "ዝመጽእ"),
        "vs" to ("VS" to "ኣንጻር"),
        "no_matches" to ("No matches" to "ጸወታ የለን"),
        "no_matches_body" to ("No fixtures match this league or search." to "ነዚ ሊግ ወይ ድለ ኣይተሰማምዐን።"),
        "no_news" to ("No news yet" to "ዜና ገና የለን"),
        "no_news_body" to ("Sport news videos and articles will appear here." to "ዜና ስፖርትን ጽሑፋትን ኣብዚ ክረኣዩ እዮም።"),
        "no_highlights" to ("No highlights synced yet" to "ሃይላይት ገና ኣይተሰናደወን"),
        "no_reels" to ("No reels synced yet" to "ሪልስ ገና ኣይተሰናደወን"),
        "sync_videos" to ("Use X Seller to sync Sport videos onto this phone. They will play here offline." to "ቪድዮ ስፖርት ብX Seller ናብዚ ስልኪ ኣእትው። ኣብዚ ብዘይ ኢንተርነት ክጻወቱ እዮም።"),
        "no_stats" to ("No stats yet" to "ኣሃዛት ገና የለዉን"),
        "no_table" to ("No table yet" to "ሰንጠረዥ ገና የለን"),
        "read_more" to ("Read story" to "ዛንታ ኣንብብ"),
        "video_news" to ("Video news" to "ዜና ቪድዮ"),
        "lead_story" to ("Lead story" to "ቀንዲ ዜና"),
        "goals" to ("Goals" to "ሹቶ"),
        "assists" to ("Assists" to "ኣሲስት"),
        "apps" to ("Apps" to "ጸወታ"),
        "rating" to ("Rating" to "ደረጃ"),
        "club" to ("Club" to "ክለብ"),
        "played" to ("P" to "ጸ"),
        "won" to ("W" to "ዓ"),
        "drawn" to ("D" to "ማ"),
        "lost" to ("L" to "ስ"),
        "gd" to ("GD" to "ፍ"),
        "pts" to ("Pts" to "ነ"),
        "table_legend" to ("P played · W won · D drawn · L lost · GD goal difference · Pts points" to "ጸ ጸወታ · ዓ ዓወት · ማ ማዕረ · ስ ስዕረት · ፍ ፍልልይ ሹቶ · ነ ነጥቢ"),
        "zone_legend" to ("Lime: Champions League   Amber: Europa   Red: relegation" to "ቀጠልያ፡ ቻምፕየንስ ሊግ   ብርቱኳን፡ ዩሮፓ   ቀይሕ፡ ምውራድ"),
        "close" to ("Close" to "ዕጸው"),
        "play" to ("Play" to "ተጻወት"),
        "all" to ("All" to "ኩሉ"),
    )
}
