package com.shammapps.xama.player

internal object FfmpegNative {
    @Volatile var available: Boolean = false
        private set

    init {
        available = try {
            System.loadLibrary("avutil")
            System.loadLibrary("swresample")
            System.loadLibrary("swscale")
            System.loadLibrary("avcodec")
            System.loadLibrary("xama_ffmpeg")
            true
        } catch (_: Throwable) {
            false
        }
    }

    external fun open(codecName: String, extra: ByteArray?): Long
    external fun close(handle: Long)
    external fun flush(handle: Long)
    external fun decodeAudio(handle: Long, input: ByteArray): ByteArray?
    external fun audioInfo(handle: Long): IntArray
    external fun decodeVideo(handle: Long, input: ByteArray, yuvOut: ByteArray): Int
}
