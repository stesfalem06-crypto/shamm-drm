package com.shammapps.xama

import android.app.Application
import com.shammapps.xama.ui.ThemeStore

class XamaApp : Application() {
    override fun onCreate() {
        super.onCreate()
        ThemeStore.apply(this)
        com.shammapps.xama.util.ThumbLoader.configure(this)
    }
}
