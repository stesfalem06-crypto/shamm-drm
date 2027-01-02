package com.shammapps.xama.share

import com.shammapps.xama.data.LibrarySort
import com.shammapps.xama.ui.ThemeStore
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class TransferPackTest {
    @Test
    fun folderPackagingKeepsFolderAndRejectsProtectedFiles() {
        assertEquals("Camera/clip.mp4", TransferPack.relativePath("Camera", "clip.mp4"))
        assertEquals("/sdcard/Download/XPlayer/Camera/clip.mp4", TransferPack.destPath("/sdcard/Download/XPlayer", "Camera/clip.mp4"))
        assertTrue(TransferPack.isShareableName("song.mp3"))
        assertFalse(TransferPack.isShareableName("movie.shammvid"))
        assertFalse(TransferPack.isShareableName("movie.shammkey"))
        assertEquals("clip (2).mp4", TransferPack.uniquePath("clip.mp4", setOf("clip.mp4")).substringAfterLast('/'))
        assertEquals("My Folder", TransferPack.safeSegment("My Folder"))
    }

    @Test
    fun themeAndSortHelpersStayStable() {
        assertEquals("light", ThemeStore.normalize("light"))
        assertEquals("dark", ThemeStore.normalize("nope"))
        assertEquals("Light", ThemeStore.label(true))
        assertEquals("Dark", ThemeStore.label(false))
        assertTrue(LibrarySort.compareNames("Clip 2", "Clip 10") < 0)
    }
}
