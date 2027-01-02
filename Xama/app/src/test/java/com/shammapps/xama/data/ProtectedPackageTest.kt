package com.shammapps.xama.data

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtectedPackageTest {
    @Test
    fun packageIdComesFromTheSharedBasename() {
        assertEquals("vid42", ProtectedPackage.idOf("vid42.shammvid"))
        assertEquals("vid42", ProtectedPackage.idOf("vid42.SHAMMKEY"))
        assertEquals("", ProtectedPackage.idOf("movie.mp4"))
    }

    @Test
    fun completePackageNeedsVideoKeyAndMetaInTheSameFolder() {
        val names = setOf("vid42.shammvid", "vid42.shammkey", "vid42.shammmeta")
        assertTrue(ProtectedPackage.complete(listOf("vid42"), names))
        assertFalse(ProtectedPackage.complete(listOf("vid42"), setOf("vid42.shammvid", "vid42.shammkey")))
        assertEquals("movies/holiday", ProtectedPackage.folderKey("Movies/Holiday/", null))
        assertEquals("movies/holiday/night", ProtectedPackage.folderKey("Movies/Holiday/Night/", null))
    }

    @Test
    fun payloadWaitsForExpectedSizeAndAQuietCopy() {
        val now = 10_000L
        assertFalse(ProtectedPackage.payloadReady(500, 1000, now - 5_000, now, stable = true))
        assertFalse(ProtectedPackage.payloadReady(1000, 1000, now - 500, now, stable = true))
        assertTrue(ProtectedPackage.payloadReady(1000, 1000, now - 5_000, now, stable = true))
        assertTrue(ProtectedPackage.payloadReady(1000, 1000, now + 60_000, now, stable = true))
        assertFalse(ProtectedPackage.payloadReady(1000, 1000, now + 60_000, now, stable = false))
        assertTrue(ProtectedPackage.keyStillCopying(40, null))
        assertFalse(ProtectedPackage.keyStillCopying(60, null))
        val family = ByteArray(8)
        family[0] = 'S'.code.toByte(); family[1] = 'H'.code.toByte(); family[2] = 'K'.code.toByte(); family[3] = '2'.code.toByte()
        family[4] = 2
        family[5] = 3
        assertEquals(284L, ProtectedPackage.expectedKeySize(family))
        assertTrue(ProtectedPackage.keyStillCopying(100, family))
        assertFalse(ProtectedPackage.keyStillCopying(284, family))
    }
}
