package com.shammapps.xama.data

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LibraryLoadGateTest {
    @Test
    fun spinnerShowsOnlyWhileTheFirstScanHasNoItems() {
        assertTrue(LibraryLoadGate.showSpinner(scanning = true, itemCount = 0, profileTab = false))
        assertFalse(LibraryLoadGate.showSpinner(scanning = false, itemCount = 0, profileTab = false))
        assertFalse(LibraryLoadGate.showSpinner(scanning = true, itemCount = 3, profileTab = false))
        assertFalse(LibraryLoadGate.showSpinner(scanning = true, itemCount = 0, profileTab = true))
    }

    @Test
    fun emptyStoragePermissionDenialAndCorruptFilesStillLeaveLoading() {
        // Fast scan finished with nothing: empty storage, denied permission, or every file skipped.
        assertTrue(LibraryLoadGate.settled(scanning = false, fastScanFinished = true))
        assertFalse(LibraryLoadGate.showSpinner(scanning = false, itemCount = 0, profileTab = false))
    }
}
