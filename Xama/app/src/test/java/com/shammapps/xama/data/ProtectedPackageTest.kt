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
        assertFalse(ProtectedPackage.payloadReady(500, 1000, now - 5_000, now))
        assertFalse(ProtectedPackage.payloadReady(1000, 1000, now - 500, now))
        assertTrue(ProtectedPackage.payloadReady(1000, 1000, now - 5_000, now))
        assertTrue(ProtectedPackage.keyLooksComplete(60, null))
        assertFalse(ProtectedPackage.keyLooksComplete(40, null))
    }
}
