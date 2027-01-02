package com.shammapps.xama.privatefolder

import com.shammapps.xama.data.LocalVideo

/** In-memory playlist for private playback. Never written into the public library cache. */
object PrivatePlayback {
    @Volatile
    var items: List<LocalVideo> = emptyList()

    fun byIds(ids: List<String>): List<LocalVideo> {
        if (ids.isEmpty() || items.isEmpty()) return emptyList()
        val map = items.associateBy { it.id }
        return ids.mapNotNull { map[it] }
    }
}
