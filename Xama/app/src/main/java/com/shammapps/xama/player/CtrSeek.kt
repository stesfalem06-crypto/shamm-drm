package com.shammapps.xama.player

/** AES-CTR seek math. Counter position is derived from the byte offset alone. */
object CtrSeek {
    const val BLOCK = 16

    fun blockIndex(byteOffset: Long): Long {
        require(byteOffset >= 0) { "offset" }
        return byteOffset / BLOCK
    }

    fun blockOffset(byteOffset: Long): Int {
        require(byteOffset >= 0) { "offset" }
        return (byteOffset % BLOCK).toInt()
    }

    /** Bytes ExoPlayer may ask for in one protected read. */
    fun clampRead(requested: Int, remaining: Long): Int {
        if (requested <= 0 || remaining <= 0L) return 0
        return minOf(requested.toLong(), remaining, MAX_READ.toLong()).toInt()
    }

    const val MAX_READ = 256 * 1024
}
