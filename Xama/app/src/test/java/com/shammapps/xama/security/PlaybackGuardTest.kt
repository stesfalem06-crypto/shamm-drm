package com.shammapps.xama.security

import com.shammapps.xama.player.CtrSeek
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PlaybackGuardTest {
    @Test
    fun ctrSeekIsConstantTimeFromByteOffset() {
        assertEquals(0L, CtrSeek.blockIndex(0))
        assertEquals(15, CtrSeek.blockOffset(15))
        assertEquals(1L, CtrSeek.blockIndex(16))
        assertEquals(0, CtrSeek.blockOffset(1_000_000))
        assertEquals(62_500L, CtrSeek.blockIndex(1_000_000))
        assertEquals(4, CtrSeek.blockOffset(1_000_004))
        assertEquals(64 * 1024, CtrSeek.clampRead(64 * 1024, 10_000_000))
        assertEquals(100, CtrSeek.clampRead(4096, 100))
        assertEquals(CtrSeek.MAX_READ, CtrSeek.clampRead(CtrSeek.MAX_READ * 2, 10_000_000))
    }

    @Test
    fun stockPhoneSignalsDoNotBlockProtectedPlayback() {
        assertEquals(0, RuntimeGuard.tracerPid("Name:\txama\nTracerPid:\t0\n"))
        assertFalse(RuntimeGuard.mapsLookHooked("/system/lib64/libandroid.so\n/vendor/lib/egl/libGLES.so\n"))
        assertFalse(
            RuntimeGuard.shouldBlockProtectedPlayback(
                debuggerConnected = false,
                tracerPid = 0,
                hooked = false,
                releaseDebuggable = false,
                emulator = false,
            )
        )
    }

    @Test
    fun debuggerHooksAndEmulatorBlockProtectedPlayback() {
        assertEquals(4321, RuntimeGuard.tracerPid("TracerPid:\t4321\n"))
        assertTrue(RuntimeGuard.mapsLookHooked("7f00 r-xp /data/local/tmp/frida-agent.so"))
        assertTrue(RuntimeGuard.mapsLookHooked("/system/framework/XposedBridge.jar"))
        assertTrue(
            RuntimeGuard.shouldBlockProtectedPlayback(
                debuggerConnected = true,
                tracerPid = 0,
                hooked = false,
                releaseDebuggable = false,
                emulator = false,
            )
        )
    }
}
