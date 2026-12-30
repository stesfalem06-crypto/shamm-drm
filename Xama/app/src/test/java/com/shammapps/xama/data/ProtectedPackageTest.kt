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
    }
}
