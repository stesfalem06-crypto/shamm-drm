package com.shammapps.xama.data

import android.content.Context

/**
 * NEW means the item appeared in the library and has not been opened yet.
 * Opened ids are stored without the 20-item continue-watching cap.
 */
object NewItems {
    private const val PREFS = "xama_new"
    private const val KEY_OPENED = "opened"
    private const val KEY_SEEDED = "seeded"

    fun isNew(opened: Set<String>, id: String): Boolean = id.isNotBlank() && id !in opened

    fun isNew(context: Context, video: LocalVideo): Boolean =
        isNew(opened(context), video.id)

    fun markOpened(context: Context, id: String) {
        if (id.isBlank()) return
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val next = opened(context).toMutableSet()
        if (!next.add(id)) return
        prefs.edit().putStringSet(KEY_OPENED, next).apply()
    }

    /**
     * First launch of this rule: items already on the phone are not marked NEW.
     * Later arrivals stay NEW until opened.
     */
    fun seedExisting(context: Context, ids: Collection<String>) {
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        if (prefs.getBoolean(KEY_SEEDED, false)) return
        val next = opened(context).toMutableSet()
        next.addAll(ids.filter { it.isNotBlank() })
        prefs.edit().putStringSet(KEY_OPENED, next).putBoolean(KEY_SEEDED, true).apply()
    }

    fun opened(context: Context): Set<String> =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getStringSet(KEY_OPENED, emptySet()) ?: emptySet()
}
