package com.shammapps.xama.storage

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LibraryPathsTest {

    @Test
    fun videoAndAudioExtensionsCoverCommonPhoneFormats() {
        assertTrue(LibraryPaths.isVideoName("clip.MKV"))
        assertTrue(LibraryPaths.isVideoName("movie.mp4"))
        assertTrue(LibraryPaths.isVideoName("cam.3gp"))
        assertTrue(LibraryPaths.isVideoName("tape.m2ts"))
        assertTrue(LibraryPaths.isAudioName("song.flac"))
        assertTrue(LibraryPaths.isAudioName("voice.amr"))
        assertFalse(LibraryPaths.isMediaName("notes.txt"))
        assertFalse(LibraryPaths.isVideoName("id.shammvid"))
        assertTrue(LibraryPaths.isProtectedSidecar("abc.shammvid"))
        assertTrue(LibraryPaths.isProtectedSidecar("abc.shammkey"))
    }

    @Test
    fun skipOsFoldersButNotUserMediaFolders() {
        assertTrue(LibraryPaths.shouldSkipDir("/storage/emulated/0/Android/data", "data"))
        assertTrue(LibraryPaths.shouldSkipDir("/storage/ABCD-1234/Android/obb/foo", "foo"))
        assertTrue(LibraryPaths.shouldSkipDir("/storage/emulated/0/DCIM/.thumbnails", ".thumbnails"))
        assertTrue(LibraryPaths.shouldSkipDir("/storage/emulated/0/Android/data/com.shammapps.xama/files/private_vault", "private_vault"))
        assertFalse(LibraryPaths.shouldSkipDir("/storage/emulated/0/DCIM/Camera", "Camera"))
        assertFalse(LibraryPaths.shouldSkipDir("/storage/ABCD-1234/Movies", "Movies"))
        assertFalse(LibraryPaths.shouldSkipDir("/storage/emulated/0/Android/media/com.whatsapp", "com.whatsapp"))
    }

    @Test
    fun volumeRootFromAppDirFindsSdCardAndPrimary() {
        assertEquals(
            "/storage/emulated/0",
            LibraryPaths.volumeRootFromAppDir("/storage/emulated/0/Android/data/com.shammapps.xama/files"),
        )
        assertEquals(
            "/storage/1A2B-3C4D",
            LibraryPaths.volumeRootFromAppDir("/storage/1A2B-3C4D/Android/media/com.shammapps.xama"),
        )
    }

    @Test
    fun folderLabelKeepsSdCardFoldersDistinct() {
        val primary = "/storage/emulated/0"
        assertEquals(
            "Camera",
            LibraryPaths.folderLabel(
                "/storage/emulated/0/DCIM/Camera/VID_1.mp4",
                "DCIM/Camera/",
                "Camera",
                "external_primary",
                primary,
            ),
        )
        assertEquals(
            "SD card · Camera",
            LibraryPaths.folderLabel(
                "/storage/1A2B-3C4D/DCIM/Camera/VID_1.mp4",
                "DCIM/Camera/",
                "Camera",
                "1a2b-3c4d",
                primary,
            ),
        )
        assertEquals(
            "SD card · Movies",
            LibraryPaths.folderLabel(
                "",
                "Movies/",
                "Movies",
                "1a2b-3c4d",
                primary,
            ),
        )
        assertTrue(LibraryPaths.isPrimaryStoragePath("/sdcard/Download/a.mp4", primary))
        assertFalse(LibraryPaths.isPrimaryStoragePath("/storage/1A2B-3C4D/Download/a.mp4", primary))
    }
}
