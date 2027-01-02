package com.shammapps.xama.data

/**
 * Loading-screen rules. The spinner is only for the first fast scan.
 * An empty result after that scan is an empty library, never a stuck load.
 */
object LibraryLoadGate {
    fun showSpinner(scanning: Boolean, itemCount: Int, profileTab: Boolean): Boolean =
        scanning && itemCount == 0 && !profileTab

    fun settled(scanning: Boolean, fastScanFinished: Boolean): Boolean =
        fastScanFinished && !scanning
}
