package com.shammapps.xama.player

import android.graphics.Bitmap
import android.os.Handler
import android.view.Surface
import androidx.media3.common.C
import androidx.media3.common.Format
import androidx.media3.common.util.UnstableApi
import androidx.media3.decoder.CryptoConfig
import androidx.media3.decoder.Decoder
import androidx.media3.decoder.DecoderInputBuffer
import androidx.media3.decoder.SimpleDecoder
import androidx.media3.decoder.VideoDecoderOutputBuffer
import androidx.media3.exoplayer.video.DecoderVideoRenderer
import androidx.media3.exoplayer.video.VideoRendererEventListener

@UnstableApi
class FfmpegVideoRenderer(
    handler: Handler?,
    listener: VideoRendererEventListener?,
) : DecoderVideoRenderer(0, handler, listener, 0) {
    override fun getName(): String = "FfmpegVideoRenderer"

    override fun setDecoderOutputMode(outputMode: Int) {
        // YUV buffers are rendered to the surface in renderOutputBufferToSurface.
    }

    override fun supportsFormat(format: Format): Int {
        if (!FfmpegNative.available || FfmpegCodecs.videoDecoder(format) == null) return C.FORMAT_UNSUPPORTED_TYPE
        return C.FORMAT_HANDLED
    }

    override fun createDecoder(format: Format, cryptoConfig: CryptoConfig?): Decoder<DecoderInputBuffer, VideoDecoderOutputBuffer, FfmpegDecoderException> {
        val name = FfmpegCodecs.videoDecoder(format) ?: throw FfmpegDecoderException("video")
        return FfmpegVideoDecoder(name, format.initializationData.firstOrNull())
    }

    override fun renderOutputBufferToSurface(outputBuffer: VideoDecoderOutputBuffer, surface: Surface) {
        val w = outputBuffer.width
        val h = outputBuffer.height
        val planes = outputBuffer.yuvPlanes ?: return
        val strides = outputBuffer.yuvStrides ?: return
        val pixels = IntArray(w * h)
        val yPlane = planes[0]
        val uPlane = planes[1]
        val vPlane = planes[2]
        for (row in 0 until h) {
            for (col in 0 until w) {
                val y = (yPlane.get(row * strides[0] + col).toInt() and 0xff) - 16
                val u = (uPlane.get((row / 2) * strides[1] + col / 2).toInt() and 0xff) - 128
                val v = (vPlane.get((row / 2) * strides[2] + col / 2).toInt() and 0xff) - 128
                val r = (298 * y + 409 * v + 128) shr 8
                val g = (298 * y - 100 * u - 208 * v + 128) shr 8
                val b = (298 * y + 516 * u + 128) shr 8
                pixels[row * w + col] = (0xff shl 24) or (r.coerceIn(0, 255) shl 16) or (g.coerceIn(0, 255) shl 8) or b.coerceIn(0, 255)
            }
        }
        val bitmap = Bitmap.createBitmap(pixels, w, h, Bitmap.Config.ARGB_8888)
        val canvas = surface.lockCanvas(null)
        canvas.drawBitmap(bitmap, null, android.graphics.Rect(0, 0, canvas.width, canvas.height), null)
        surface.unlockCanvasAndPost(canvas)
        bitmap.recycle()
        outputBuffer.release()
    }
}

@UnstableApi
class FfmpegVideoDecoder(codec: String, extra: ByteArray?) :
    SimpleDecoder<DecoderInputBuffer, VideoDecoderOutputBuffer, FfmpegDecoderException>(
        arrayOf(DecoderInputBuffer(DecoderInputBuffer.BUFFER_REPLACEMENT_MODE_NORMAL)),
        arrayOf(VideoDecoderOutputBuffer { }),
    ) {
    private val handle = FfmpegNative.open(codec, extra)
    private var scratch = ByteArray(0)

    init {
        if (handle == 0L) throw FfmpegDecoderException("Could not open $codec")
        setInitialInputBufferSize(256 * 1024)
    }

    override fun getName(): String = "ffmpeg-video"
    override fun createInputBuffer(): DecoderInputBuffer =
        DecoderInputBuffer(DecoderInputBuffer.BUFFER_REPLACEMENT_MODE_NORMAL)
    override fun createOutputBuffer(): VideoDecoderOutputBuffer = VideoDecoderOutputBuffer { releaseOutputBuffer(it) }
    override fun createUnexpectedDecodeException(error: Throwable): FfmpegDecoderException =
        FfmpegDecoderException(error.message ?: "decode", error)

    override fun decode(inputBuffer: DecoderInputBuffer, outputBuffer: VideoDecoderOutputBuffer, reset: Boolean): FfmpegDecoderException? {
        if (reset) FfmpegNative.flush(handle)
        val input = inputBuffer.data ?: return null
        val bytes = ByteArray(input.remaining())
        input.get(bytes)
        if (scratch.size < 3840 * 2160 * 3 / 2) scratch = ByteArray(3840 * 2160 * 3 / 2)
        val packed = FfmpegNative.decodeVideo(handle, bytes, scratch)
        if (packed == 0) return null
        val w = packed ushr 16
        val h = packed and 0xffff
        if (!outputBuffer.initForYuvFrame(w, h, w, w / 2, VideoDecoderOutputBuffer.COLORSPACE_BT601)) {
            return FfmpegDecoderException("yuv")
        }
        val ySize = w * h
        outputBuffer.yuvPlanes!![0].put(scratch, 0, ySize)
        outputBuffer.yuvPlanes!![1].put(scratch, ySize, ySize / 4)
        outputBuffer.yuvPlanes!![2].put(scratch, ySize + ySize / 4, ySize / 4)
        outputBuffer.timeUs = inputBuffer.timeUs
        return null
    }

    override fun release() {
        super.release()
        FfmpegNative.close(handle)
    }
}
