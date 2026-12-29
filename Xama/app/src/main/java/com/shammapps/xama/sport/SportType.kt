package com.shammapps.xama.sport

import android.content.Context
import android.graphics.Typeface
import android.widget.TextView

/** Bundled Latin + Ethiopic faces so Ge'ez labels render on API 24 phones. */
object SportType {
    @Volatile private var regular: Typeface? = null
    @Volatile private var bold: Typeface? = null

    fun regular(context: Context): Typeface {
        regular?.let { return it }
        val loaded = load(context, "fonts/sport_sans.ttf")
        regular = loaded
        return loaded
    }

    fun bold(context: Context): Typeface {
        bold?.let { return it }
        val loaded = load(context, "fonts/sport_sans_bold.ttf")
        bold = loaded
        return loaded
    }

    fun apply(view: TextView, tigrinya: Boolean, bold: Boolean = false) {
        view.typeface = when {
            tigrinya && bold -> bold(view.context)
            tigrinya -> regular(view.context)
            bold -> Typeface.DEFAULT_BOLD
            else -> Typeface.DEFAULT
        }
        view.includeFontPadding = true
        if (tigrinya) view.setLineSpacing(0f, 1.12f)
    }

    private fun load(context: Context, asset: String): Typeface = try {
        Typeface.createFromAsset(context.assets, asset)
    } catch (_: Exception) {
        Typeface.SANS_SERIF
    }
}
