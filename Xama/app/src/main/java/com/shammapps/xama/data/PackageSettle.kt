package com.shammapps.xama.data

import java.util.concurrent.ConcurrentHashMap

/** Remembers package sizes so a copy that is still growing is not opened or moved. */
object PackageSettle {
    private data class Snap(val video: Long, val key: Long, val meta: Long, val sameCount: Int)

    private val seen = ConcurrentHashMap<String, Snap>()

    @Volatile
    var needsRecheck: Boolean = false
        private set

    @Volatile
    var recheckDelayMs: Long = 3_500L
        private set

    fun beginScan() {
        needsRecheck = false
    }

    /** True when this look matches the previous sizes. The first look is not treated as a change. */
    fun stable(id: String, video: Long, key: Long, meta: Long): Boolean {
        val prev = seen[id]
        val same = prev != null && prev.video == video && prev.key == key && prev.meta == meta
        val sameCount = if (same) prev!!.sameCount + 1 else 0
        seen[id] = Snap(video, key, meta, sameCount)
        return prev == null || same
    }

    /**
     * Ask for another library look only while a package is still changing, or once more
     * after it first goes quiet. A cancelled copy that stays the same size stops retrying.
     */
    fun defer(id: String, changing: Boolean) {
        val sameCount = seen[id]?.sameCount ?: 0
        if (changing || sameCount < 2) {
            needsRecheck = true
            recheckDelayMs = when {
                sameCount <= 0 -> 3_500L
                sameCount == 1 -> 7_000L
                else -> 12_000L
            }
        }
    }

    fun defer() {
        needsRecheck = true
    }
}
