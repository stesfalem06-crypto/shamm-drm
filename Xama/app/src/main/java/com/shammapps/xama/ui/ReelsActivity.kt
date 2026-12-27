package com.shammapps.xama.ui

import android.os.Bundle
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.appcompat.app.AppCompatActivity
import androidx.recyclerview.widget.RecyclerView
import androidx.viewpager2.widget.ViewPager2
import com.shammapps.xama.R
import com.shammapps.xama.crypto.ShammKeyResolver
import com.shammapps.xama.data.LibraryCache
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.data.VideoRepository
import com.shammapps.xama.data.WatchHistory
import com.shammapps.xama.security.SecurityGuard

class ReelsActivity : AppCompatActivity() {

    private lateinit var pager: ViewPager2
    private lateinit var adapter: ReelsAdapter
    private var videos: List<LocalVideo> = emptyList()

    private fun recycler(): RecyclerView? =
        if (::pager.isInitialized && pager.childCount > 0) pager.getChildAt(0) as? RecyclerView else null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (intent.getBooleanExtra(PrivateFolderActivity.EXTRA_PRIVATE, false)) {
            SecurityGuard.enableScreenshotProtection(this)
        }
        setContentView(R.layout.activity_reels)

        // Back always returns to library (never kills the process)
        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                finish()
            }
        })

        findViewById<android.view.View>(R.id.reelsBack).setOnClickListener { finish() }

        val ids = intent.getStringArrayListExtra("video_ids") ?: arrayListOf()
        val startIndex = intent.getIntExtra(MainActivity.EXTRA_START_INDEX, 0)

        // Use the library snapshot from the main screen; rescan only if it's gone
        // (e.g. process was recreated).
        videos = LibraryCache.byIds(ids).ifEmpty { com.shammapps.xama.privatefolder.PrivatePlayback.byIds(ids) }
        if (videos.isEmpty()) {
            val repo = VideoRepository(this)
            val all = try { repo.mergeLibrary(repo.loadFast(), repo.loadWalk()) } catch (_: Exception) { emptyList() }
            val byId = all.associateBy { it.id }
            videos = ids.mapNotNull { byId[it] }
        }
        if (videos.isEmpty()) {
            val privateById = com.shammapps.xama.privatefolder.PrivateStore.asVideos(this).associateBy { it.id }
            videos = ids.mapNotNull { privateById[it] }
        }

        if (videos.isEmpty()) {
            finish()
            return
        }

        if (videos.any { it.isEncrypted } || intent.getBooleanExtra(PrivateFolderActivity.EXTRA_PRIVATE, false)) {
            SecurityGuard.enableScreenshotProtection(this)
            if (SecurityGuard.isEnvironmentCompromised(this)) {
                Toast.makeText(this, "This device can't play protected videos.", Toast.LENGTH_LONG).show()
                finish()
                return
            }
            if (videos.any { it.isEncrypted } && SecurityGuard.hasCaptureDisplay(this)) {
                Toast.makeText(this, "Protected videos can't play while the screen is being cast or mirrored.", Toast.LENGTH_LONG).show()
                finish()
                return
            }
        }

        // One decoder/audio owner: pause any background session before Reels takes over.
        runCatching { com.shammapps.xama.player.PlaybackService.instance?.currentPlayer()?.let { if (it.isPlaying) it.pause() } }
        val resolver = ShammKeyResolver(this)
        adapter = ReelsAdapter(videos, resolver) { pos, positionMs ->
            val v = videos.getOrNull(pos)
            if (!com.shammapps.xama.player.BackgroundPlay.isAllowed(v)) {
                com.shammapps.xama.player.BackgroundPlay.refuseToast(this)
            } else {
                val rv = recycler()?.findViewHolderForAdapterPosition(pos)
                if (rv is ReelsAdapter.ReelHolder) adapter.setPlaying(rv, false)
                com.shammapps.xama.player.BackgroundPlay.start(this, videos, pos, positionMs) { finish() }
            }
        }

        pager = findViewById(R.id.reelsPager)
        pager.offscreenPageLimit = 1 // only keep neighbors — major memory win
        pager.adapter = adapter
        val start = startIndex.coerceIn(0, videos.size - 1)
        pager.setCurrentItem(start, false)
        WatchHistory.record(this, videos[start].id)

        pager.registerOnPageChangeCallback(object : ViewPager2.OnPageChangeCallback() {
            override fun onPageSelected(position: Int) {
                val rv = recycler() ?: return
                for (i in videos.indices) {
                    val holder = rv.findViewHolderForAdapterPosition(i)
                    if (holder is ReelsAdapter.ReelHolder) {
                        adapter.setPlaying(holder, i == position)
                    }
                }
                if (position in videos.indices) {
                    WatchHistory.record(this@ReelsActivity, videos[position].id)
                }
            }
        })

        // Start playback on first page after layout
        pager.post {
            val holder = recycler()?.findViewHolderForAdapterPosition(start)
            if (holder is ReelsAdapter.ReelHolder) adapter.setPlaying(holder, true)
        }
    }

    override fun onDestroy() {
        if (::adapter.isInitialized) adapter.releaseAll()
        if (::pager.isInitialized) pager.adapter = null
        super.onDestroy()
    }

    override fun onPause() {
        super.onPause()
        if (!::pager.isInitialized) return
        if (isFinishing && ::adapter.isInitialized) { adapter.releaseAll(); return }
        val holder = recycler()?.findViewHolderForAdapterPosition(pager.currentItem)
        if (holder is ReelsAdapter.ReelHolder) adapter.setPlaying(holder, false)
    }

    override fun onResume() {
        super.onResume()
        if (videos.any { it.isEncrypted }) {
            SecurityGuard.enableScreenshotProtection(this)
            if (SecurityGuard.hasCaptureDisplay(this)) {
                Toast.makeText(this, "Protected videos can't play while the screen is being cast or mirrored.", Toast.LENGTH_LONG).show()
                finish()
                return
            }
        }
        if (!::pager.isInitialized) return
        val holder = recycler()?.findViewHolderForAdapterPosition(pager.currentItem)
        if (holder is ReelsAdapter.ReelHolder) adapter.setPlaying(holder, true)
    }
}
