package com.shammapps.xama.data

import java.util.concurrent.ConcurrentHashMap

/** Remembers package sizes so a copy that is still growing is not opened or moved. */
object PackageSettle {
    private data class Snap(val video: Long, val key: Long, val meta: Long)

    private val seen = ConcurrentHashMap<String, Snap>()

    @Volatile
    var needsRecheck: Boolean = false
        private set

    fun beginScan() {
        needsRecheck = false
    }

    /** False only when a previous look saw a different size, so the copy is still growing. */
    fun stable(id: String, video: Long, key: Long, meta: Long): Boolean {
        val prev = seen.put(id, Snap(video, key, meta))
        if (prev == null) return true
        val same = prev.video == video && prev.key == key && prev.meta == meta
        if (!same) needsRecheck = true
        return same
    }

    fun defer() {
        needsRecheck = true
    }
}
