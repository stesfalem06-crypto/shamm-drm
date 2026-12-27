package com.shammapps.xama.security

import android.app.Activity
import android.hardware.display.DisplayManager
import android.os.Handler
import android.os.Looper

/** Stops protected playback if casting or mirroring starts while the screen is open. */
class CaptureWatch(
    private val activity: Activity,
    private val onCapture: () -> Unit,
) : DisplayManager.DisplayListener {
    private val main = Handler(Looper.getMainLooper())
    private var registered = false

    fun start() {
        if (registered) return
        val dm = activity.getSystemService(DisplayManager::class.java) ?: return
        dm.registerDisplayListener(this, main)
        registered = true
        if (SecurityGuard.hasCaptureDisplay(activity)) onCapture()
    }

    fun stop() {
        if (!registered) return
        activity.getSystemService(DisplayManager::class.java)?.unregisterDisplayListener(this)
        registered = false
    }

    override fun onDisplayAdded(displayId: Int) = check()
    override fun onDisplayRemoved(displayId: Int) = check()
    override fun onDisplayChanged(displayId: Int) = check()

    private fun check() {
        if (!activity.isFinishing && SecurityGuard.hasCaptureDisplay(activity)) onCapture()
    }
}
