package com.shammapps.xama.security

import android.app.Activity
import android.content.Context
import android.content.pm.ApplicationInfo
import android.hardware.display.DisplayManager
import android.os.Debug
import android.view.Display
import android.view.Window
import android.view.WindowManager
import com.shammapps.xama.BuildConfig
import java.io.File

/**
 * Screenshot, capture, and runtime checks for protected playback.
 * Stock phones must not trip these checks.
 */
object SecurityGuard {

    fun enableScreenshotProtection(activity: Activity) {
        protectWindow(activity.window)
    }

    fun protectWindow(window: Window?) {
        window ?: return
        window.setFlags(
            WindowManager.LayoutParams.FLAG_SECURE,
            WindowManager.LayoutParams.FLAG_SECURE,
        )
    }

    fun isEnvironmentCompromised(activity: Activity): Boolean {
        val debugger = Debug.isDebuggerConnected() || Debug.waitingForDebugger()
        val tracer = readTracerPid()
        val hooked = readMapsHooked()
        val debuggable = !BuildConfig.DEBUG &&
            (activity.applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE) != 0
        return RuntimeGuard.shouldBlockProtectedPlayback(
            debuggerConnected = debugger,
            tracerPid = tracer,
            hooked = hooked,
            releaseDebuggable = debuggable,
            emulator = isLikelyEmulator(),
        )
    }

    /** True when a presentation, virtual, or external display can capture the screen. */
    fun hasCaptureDisplay(context: Context): Boolean {
        val dm = context.getSystemService(DisplayManager::class.java) ?: return false
        return dm.displays.any { display ->
            if (display.displayId == Display.DEFAULT_DISPLAY) return@any false
            val presentation = display.flags and Display.FLAG_PRESENTATION != 0
            val virtual = android.os.Build.VERSION.SDK_INT >= 19 &&
                display.flags and Display.FLAG_PRIVATE == 0 &&
                presentation
            presentation || virtual || display.name.contains("cast", ignoreCase = true) ||
                display.name.contains("overlay", ignoreCase = true)
        }
    }

    private fun readTracerPid(): Int = try {
        RuntimeGuard.tracerPid(File("/proc/self/status").readText())
    } catch (_: Exception) {
        0
    }

    private fun readMapsHooked(): Boolean = try {
        RuntimeGuard.mapsLookHooked(File("/proc/self/maps").readText())
    } catch (_: Exception) {
        0 == 1
    }

    private fun isLikelyEmulator(): Boolean {
        val fp = android.os.Build.FINGERPRINT
        val model = android.os.Build.MODEL
        val manufacturer = android.os.Build.MANUFACTURER
        return fp.startsWith("generic") || fp.startsWith("unknown") ||
            model.contains("google_sdk") || model.contains("Emulator") ||
            model.contains("Android SDK built for x86") ||
            manufacturer.contains("Genymotion") ||
            (android.os.Build.BRAND.startsWith("generic") && android.os.Build.DEVICE.startsWith("generic")) ||
            "google_sdk" == android.os.Build.PRODUCT
    }
}
