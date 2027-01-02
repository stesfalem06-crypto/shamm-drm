package com.shammapps.xama.data

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ReceiptLedgerTest {
    @Test
    fun sha256IsLowercaseHexOfTheRawKeyBytes() {
        val hash = ReceiptLedger.sha256Hex(byteArrayOf(1, 2, 3))
        assertEquals(64, hash.length)
        assertEquals(hash, hash.lowercase())
        assertTrue(hash.all { it in '0'..'9' || it in 'a'..'f' })
    }

    @Test
    fun duplicateVideoAndKeyIsIgnoredAndOldestReceiptsDropAfter500() {
        val first = ReceiptLedger.Receipt("vid", "a".repeat(64), 10, "2026-12-30T11:00:00Z")
        val once = ReceiptLedger.append(emptyList(), first)
        val again = ReceiptLedger.append(once, first.copy(receivedAtUtc = "2026-12-30T12:00:00Z"))
        assertEquals(1, again.size)
        assertEquals("2026-12-30T11:00:00Z", again[0].receivedAtUtc)

        var list = emptyList<ReceiptLedger.Receipt>()
        for (i in 1..501) {
            val hash = "%064x".format(i)
            list = ReceiptLedger.append(list, ReceiptLedger.Receipt("v$i", hash, i.toLong(), "2026-12-30T11:00:00Z"))
        }
        assertEquals(500, list.size)
        assertEquals("v2", list.first().videoId)
        assertEquals("v501", list.last().videoId)
        assertFalse(list.any { it.videoId == "v1" })
    }
}
