package com.shammapps.xama.ui

import android.content.Context
import androidx.appcompat.app.AppCompatDelegate

/** Persisted Light / Dark choice. Playback screens stay dark on their own. */
object ThemeStore {
    private const val PREFS = "xama_ui"
    private const val KEY = "theme"

    fun isLight(context: Context): Boolean =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(KEY, "dark") == "light"

    fun setLight(context: Context, light: Boolean) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit()
            .putString(KEY, if (light) "light" else "dark")
            .apply()
        apply(context)
    }

    fun apply(context: Context) {
        AppCompatDelegate.setDefaultNightMode(
            if (isLight(context)) AppCompatDelegate.MODE_NIGHT_NO else AppCompatDelegate.MODE_NIGHT_YES
        )
    }

    fun label(light: Boolean): String = if (light) "Light" else "Dark"

    fun normalize(value: String?): String = if (value == "light") "light" else "dark"
}
