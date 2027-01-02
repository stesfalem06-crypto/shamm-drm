package com.shammapps.xama.util

/** Pure thumbnail memory helpers, safe to unit-test on the JVM. */
object ThumbBudget {
    fun cacheKb(maxMemory: Long, lowRam: Boolean): Int {
        val divisor = if (lowRam) 24 else 12
        val cap = if (lowRam) 8_192 else 24_576
        return (maxMemory / 1024 / divisor).toInt().coerceIn(2_048, cap)
    }

    fun sampleSize(width: Int, maxW: Int): Int {
        if (width <= 0 || maxW <= 0) return 1
        var sample = 1
        while (width / (sample * 2) >= maxW) sample *= 2
        return sample
    }
}
