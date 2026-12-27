package com.shammapps.xama.util

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import android.widget.ImageView
import com.shammapps.xama.R
import com.shammapps.xama.data.LocalVideo
import java.util.concurrent.Executors

/**
 * Bounded thumbnail / album-art extractor. One shared pool + memory cache so
 * the library never opens dozens of MediaMetadataRetriever instances at once
 * (main cause of freezes / OOM kills).
 *
 * Protected videos are never decoded for thumbnails (their bytes are encrypted).
 */
object ThumbLoader {
    private val main = Handler(Looper.getMainLooper())
    // 2 workers max — MMR is heavy; more = stalls and crashes
    private val pool = Executors.newFixedThreadPool(2)
    @Volatile private var lowRam = false
    private val cache: LruCache<String, Bitmap> = object : LruCache<String, Bitmap>(ThumbBudget.cacheKb(Runtime.getRuntime().maxMemory(), false)) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount / 1024
    }

    fun configure(context: Context) {
        val am = context.getSystemService(Context.ACTIVITY_SERVICE) as? android.app.ActivityManager
        lowRam = am?.isLowRamDevice == true
        cache.resize(ThumbBudget.cacheKb(Runtime.getRuntime().maxMemory(), lowRam))
    }
    /** Remembers audio files with no embedded art so we don't retry them. */
    private val noArt = HashSet<String>()
    private val jobs = java.util.WeakHashMap<ImageView, java.util.concurrent.Future<*>>()

    fun cancel(into: ImageView) {
        synchronized(jobs) { jobs.remove(into)?.cancel(true) }
        into.tag = null
    }

    fun load(context: Context, video: LocalVideo, into: ImageView, tagKey: Any) {
        if (video.isEncrypted) {
            // Protected: only plain poster files (shipped by X Seller or captured in-app).
            into.tag = tagKey
            into.setImageDrawable(null)
            into.setBackgroundResource(R.drawable.thumb_protected)
            val pkey = "poster:" + video.id
            cache.get(pkey)?.let { into.setImageBitmap(it); into.background = null; return }
            val app = context.applicationContext
            pool.execute {
                val file = Posters.bestFile(app, video.id, video.posterPath)
                val bmp = file?.let { Posters.decode(it, 480) }
                if (bmp != null) synchronized(cache) { cache.put(pkey, bmp) }
                main.post {
                    if (into.tag == tagKey && bmp != null) {
                        into.setImageBitmap(bmp)
                        into.background = null
                    }
                }
            }
            return
        }
        val key = video.contentUri ?: video.filePath
        if (key.isBlank()) return

        into.tag = tagKey
        into.setImageDrawable(null)
        // Audio rows draw their own placeholder underneath the image view.
        if (video.isAudio) into.background = null else into.setBackgroundResource(R.drawable.thumb_placeholder)

        cache.get(key)?.let { bmp ->
            if (into.tag == tagKey) {
                into.setImageBitmap(bmp)
                into.background = null
            }
            return
        }
        if (video.isAudio && synchronized(noArt) { key in noArt }) return

        val app = context.applicationContext
        cancel(into)
        into.tag = tagKey
        val future = pool.submit {
            if (into.tag != tagKey) return@submit
            val bmp = extract(app, video, 320)
            if (bmp != null) {
                synchronized(cache) { cache.put(key, bmp) }
            } else if (video.isAudio) {
                synchronized(noArt) { noArt.add(key) }
            }
            main.post {
                if (into.tag == tagKey && bmp != null) {
                    into.setImageBitmap(bmp)
                    into.background = null
                }
            }
        }
        synchronized(jobs) { jobs[into] = future }
    }

    fun invalidate(id: String) {
        synchronized(cache) { cache.remove("poster:$id") }
    }

    /** Larger artwork for the audio player screen (not cached). */
    fun loadLarge(context: Context, video: LocalVideo, callback: (Bitmap?) -> Unit) {
        if (video.isEncrypted) { callback(null); return }
        val app = context.applicationContext
        pool.execute {
            val bmp = extract(app, video, 900)
            main.post { callback(bmp) }
        }
    }

    private fun extract(context: Context, video: LocalVideo, maxW: Int): Bitmap? {
        val r = MediaMetadataRetriever()
        return try {
            when {
                !video.contentUri.isNullOrBlank() ->
                    r.setDataSource(context, Uri.parse(video.contentUri))
                video.filePath.isNotBlank() -> r.setDataSource(video.filePath)
                else -> return null
            }
            // Prefer embedded picture (album art / poster) when available (fast)
            val embedded = try {
                r.embeddedPicture?.let { decodeSampled(it, maxW) }
            } catch (_: Exception) {
                null
            }
            val target = if (lowRam) minOf(maxW, 240) else maxW
            val raw = embedded ?: if (video.isAudio) null else frame(r, target)
            scale(raw, target)
        } catch (_: Throwable) {
            null
        } finally {
            try { r.release() } catch (_: Exception) {}
        }
    }

    private fun decodeSampled(bytes: ByteArray, maxW: Int): Bitmap? {
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
        val sample = ThumbBudget.sampleSize(bounds.outWidth, maxW)
        return BitmapFactory.decodeByteArray(bytes, 0, bytes.size, BitmapFactory.Options().apply {
            inSampleSize = sample
            inPreferredConfig = Bitmap.Config.RGB_565
        })
    }

    private fun frame(r: MediaMetadataRetriever, maxW: Int): Bitmap? {
        return try {
            if (android.os.Build.VERSION.SDK_INT >= 27) {
                r.getScaledFrameAtTime(1_000_000, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, maxW, maxW)
            } else {
                r.getFrameAtTime(1_000_000, MediaMetadataRetriever.OPTION_CLOSEST_SYNC)
            }
        } catch (_: Throwable) {
            r.getFrameAtTime(1_000_000, MediaMetadataRetriever.OPTION_CLOSEST_SYNC)
        }
    }

    private fun scale(src: Bitmap?, maxW: Int): Bitmap? {
        if (src == null || src.isRecycled) return null
        if (src.width <= maxW) return src
        val h = (src.height * (maxW.toFloat() / src.width)).toInt().coerceAtLeast(1)
        return try {
            val out = Bitmap.createScaledBitmap(src, maxW, h, true)
            if (out != src) src.recycle()
            out
        } catch (_: Throwable) {
            src
        }
    }
}
