package com.shammapps.xama.data

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LibrarySortTest {
    @Test
    fun naturalNameOrderIsCaseInsensitive() {
        val names = listOf("clip 10", "Clip 2", "alpha", "Beta")
        val sorted = names.sortedWith { a, b -> LibrarySort.compareNames(a, b) }
        assertEquals(listOf("alpha", "Beta", "Clip 2", "clip 10"), sorted)
        assertTrue(LibrarySort.compareNames("Movie", "movie") == 0)
    }
}
