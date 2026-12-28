package com.shammapps.xama.data

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class TrailerScanTest {
    @Test
    fun trailerFoldersAreRecognizedOffline() {
        assertTrue(TrailerScan.isTrailer(LocalVideo(id = "1", title = "T", filePath = "/sdcard/Movies/Xama/Trailers/a.mp4", isEncrypted = false, folderName = "Trailers")))
        assertFalse(TrailerScan.isTrailer(LocalVideo(id = "2", title = "M", filePath = "/sdcard/Movies/clip.mp4", isEncrypted = false, folderName = "Movies")))
    }
}
