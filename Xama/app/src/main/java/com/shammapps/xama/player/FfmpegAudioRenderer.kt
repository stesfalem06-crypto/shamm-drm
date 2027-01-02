package com.shammapps.xama.player

import androidx.media3.common.C
import androidx.media3.common.Format
import androidx.media3.common.MimeTypes
import androidx.media3.common.util.UnstableApi
import androidx.media3.decoder.CryptoConfig
import androidx.media3.decoder.Decoder
import androidx.media3.decoder.DecoderInputBuffer
import androidx.media3.decoder.SimpleDecoder
import androidx.media3.decoder.SimpleDecoderOutputBuffer
import androidx.media3.exoplayer.audio.DecoderAudioRenderer
import java.nio.ByteBuffer

@UnstableApi
class FfmpegAudioRenderer : DecoderAudioRenderer<FfmpegAudioDecoder>() {
    override fun getName(): String = "FfmpegAudioRenderer"

    override fun supportsFormatInternal(format: Format): Int {
        if (!FfmpegNative.available || FfmpegCodecs.audioDecoder(format) == null) return C.FORMAT_UNSUPPORTED_TYPE
        return C.FORMAT_HANDLED
    }

    override fun createDecoder(format: Format, mediaCrypto: CryptoConfig?): FfmpegAudioDecoder {
        val name = FfmpegCodecs.audioDecoder(format) ?: throw IllegalStateException("audio")
        val extra = format.initializationData.firstOrNull()
        return FfmpegAudioDecoder(name, extra)
    }

    override fun getOutputFormat(decoder: FfmpegAudioDecoder): Format {
        val info = decoder.info()
        return Format.Builder()
            .setSampleMimeType(MimeTypes.AUDIO_RAW)
            .setChannelCount(info[1].coerceAtLeast(1))
            .setSampleRate(info[0].coerceAtLeast(8000))
            .setPcmEncoding(C.ENCODING_PCM_16BIT)
            .build()
    }
}

@UnstableApi
class FfmpegAudioDecoder(codec: String, extra: ByteArray?) :
    SimpleDecoder<DecoderInputBuffer, SimpleDecoderOutputBuffer, FfmpegDecoderException>(
        arrayOf(DecoderInputBuffer(DecoderInputBuffer.BUFFER_REPLACEMENT_MODE_NORMAL)),
        arrayOf(SimpleDecoderOutputBuffer { }),
    ) {
    private val handle = FfmpegNative.open(codec, extra)

    init {
        if (handle == 0L) throw FfmpegDecoderException("Could not open $codec")
        setInitialInputBufferSize(16 * 1024)
    }

    fun info(): IntArray = FfmpegNative.audioInfo(handle)

    override fun getName(): String = "ffmpeg-audio"
    override fun createInputBuffer(): DecoderInputBuffer =
        DecoderInputBuffer(DecoderInputBuffer.BUFFER_REPLACEMENT_MODE_NORMAL)
    override fun createOutputBuffer(): SimpleDecoderOutputBuffer = SimpleDecoderOutputBuffer { releaseOutputBuffer(it) }
    override fun createUnexpectedDecodeException(error: Throwable): FfmpegDecoderException =
        FfmpegDecoderException(error.message ?: "decode", error)

    override fun decode(inputBuffer: DecoderInputBuffer, outputBuffer: SimpleDecoderOutputBuffer, reset: Boolean): FfmpegDecoderException? {
        if (reset) FfmpegNative.flush(handle)
        val input = inputBuffer.data ?: return null
        val bytes = ByteArray(input.remaining())
        input.get(bytes)
        val pcm = FfmpegNative.decodeAudio(handle, bytes) ?: return FfmpegDecoderException("audio decode failed")
        outputBuffer.init(inputBuffer.timeUs, pcm.size)
        outputBuffer.data!!.put(pcm)
        outputBuffer.data!!.flip()
        return null
    }

    override fun release() {
        super.release()
        FfmpegNative.close(handle)
    }
}

@UnstableApi
class FfmpegDecoderException : androidx.media3.decoder.DecoderException {
    constructor(message: String) : super(message)
    constructor(message: String, cause: Throwable) : super(message, cause)
}
