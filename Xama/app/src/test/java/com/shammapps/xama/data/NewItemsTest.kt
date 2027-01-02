package com.shammapps.xama.data

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class NewItemsTest {
    @Test
    fun unopenedItemIsNewAndOpenedItemIsNot() {
        assertTrue(NewItems.isNew(emptySet(), "clip-1"))
        assertFalse(NewItems.isNew(setOf("clip-1"), "clip-1"))
        assertFalse(NewItems.isNew(emptySet(), ""))
    }
}
