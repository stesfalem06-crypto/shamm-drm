package com.shammapps.xama.security

/** Pure checks so hook/debugger rules can be unit-tested without a device. */
object RuntimeGuard {
    fun tracerPid(status: String): Int {
        val line = status.lineSequence().firstOrNull { it.startsWith("TracerPid:") } ?: return 0
        return line.substringAfter(':').trim().toIntOrNull() ?: 0
    }

    fun mapsLookHooked(maps: String): Boolean {
        val text = maps.lowercase()
        return HOOK_MARKERS.any { it in text }
    }

    fun shouldBlockProtectedPlayback(
        debuggerConnected: Boolean,
        tracerPid: Int,
        hooked: Boolean,
        releaseDebuggable: Boolean,
        emulator: Boolean,
    ): Boolean = debuggerConnected || tracerPid > 0 || hooked || releaseDebuggable || emulator

    private val HOOK_MARKERS = listOf(
        "frida",
        "libgadget",
        "xposed",
        "substrate",
        "libsubstrate",
    )
}
