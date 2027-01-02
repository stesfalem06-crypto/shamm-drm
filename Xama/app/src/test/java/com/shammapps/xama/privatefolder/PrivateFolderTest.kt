package com.shammapps.xama.privatefolder

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PrivateFolderTest {
    @Test
    fun pinHashVerifiesAndRejectsWrongPin() {
        val salt = PrivatePin.newSalt()
        val hash = PrivatePin.hash("2580", salt)
        val saltHex = PrivatePin.toHex(salt)
        assertTrue(PrivatePin.verify("2580", saltHex, hash))
        assertFalse(PrivatePin.verify("2581", saltHex, hash))
        assertFalse(hash.contains("2580"))
        assertTrue(PrivatePin.isFourDigitPin("2580"))
        assertFalse(PrivatePin.isFourDigitPin("258"))
        assertFalse(PrivatePin.verify("2580", "zz", hash))
    }

    @Test
    fun recoveryResetReplacesTheOldPinHash() {
        val oldSalt = PrivatePin.newSalt()
        val oldHash = PrivatePin.hash("1111", oldSalt)
        val newSalt = PrivatePin.newSalt()
        val newHash = PrivatePin.hash("2222", newSalt)
        assertTrue(PrivatePin.verify("2222", PrivatePin.toHex(newSalt), newHash))
        assertFalse(PrivatePin.verify("1111", PrivatePin.toHex(newSalt), newHash))
        assertTrue(PrivatePin.verify("1111", PrivatePin.toHex(oldSalt), oldHash))
    }

    @Test
    fun recoveryAnswerIsNormalizedBeforeHash() {
        val salt = PrivatePin.newSalt()
        val hash = PrivatePin.hash(PrivatePin.normalizeAnswer("  Blue Sky "), salt)
        assertTrue(PrivatePin.verify(PrivatePin.normalizeAnswer("blue sky"), PrivatePin.toHex(salt), hash))
        assertFalse(PrivatePin.verify(PrivatePin.normalizeAnswer("red sky"), PrivatePin.toHex(salt), hash))
    }

    @Test
    fun restoreUsesOriginalFolderOrFallbackAndAvoidsDuplicateNames() {
        val original = PrivateVaultIndex.restorePath(
            "/sdcard/Movies/clip.mp4",
            originalDirExists = true,
            fallbackDir = "/sdcard/Download",
            takenNames = emptySet(),
        )
        assertEquals("/sdcard/Movies/clip.mp4", original)

        val fallback = PrivateVaultIndex.restorePath(
            "/sdcard/Movies/clip.mp4",
            originalDirExists = false,
            fallbackDir = "/sdcard/Download",
            takenNames = setOf("clip.mp4"),
        )
        assertEquals("/sdcard/Download/clip (2).mp4", fallback)
        assertEquals("song (2).mp3", PrivateVaultIndex.uniqueName("song.mp3", setOf("song.mp3")))
        assertTrue(PrivateVaultIndex.isVaultPath("/data/vault/a.mp4", "/data/vault"))
        assertFalse(PrivateVaultIndex.isVaultPath("/sdcard/Movies/a.mp4", "/data/vault"))
    }
}
