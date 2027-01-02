package com.shammapps.xama.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.io.File

class PublicDownloadsTest {
    @Test
    fun relativePathUsesDownloadFolder() {
        assertEquals("Download/XPlayer/", PublicDownloads.relativeUnderDownload(File("/storage/emulated/0/Download/XPlayer/clip.mp4")))
        assertEquals("Movies/Clips/", PublicDownloads.relativeUnderDownload(File("/storage/emulated/0/Movies/Clips/clip.mp4")))
        assertNull(PublicDownloads.relativeUnderDownload(File("/data/data/clip.mp4")))
    }
}
