package com.shammapps.xama.privatefolder

/** In-memory unlock flag. Process death locks private playback again. */
object PrivateSession {
    @Volatile var unlocked: Boolean = false
}
