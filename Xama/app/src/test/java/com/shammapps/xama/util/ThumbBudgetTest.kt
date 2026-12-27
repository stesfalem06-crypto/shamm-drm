package com.shammapps.xama.util

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class ThumbBudgetTest {
    @Test
    fun lowRamCacheIsSmallerAndFramesAreSampled() {
        val normal = ThumbBudget.cacheKb(256L * 1024 * 1024, lowRam = false)
        val low = ThumbBudget.cacheKb(256L * 1024 * 1024, lowRam = true)
        assertTrue(low < normal)
        assertEquals(1, ThumbBudget.sampleSize(320, 320))
        assertEquals(4, ThumbBudget.sampleSize(1280, 320))
        assertEquals(4, ThumbBudget.sampleSize(1920, 320))
    }
}
