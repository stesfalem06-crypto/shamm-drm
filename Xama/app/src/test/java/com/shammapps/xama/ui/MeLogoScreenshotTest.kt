package com.shammapps.xama.ui

import android.view.LayoutInflater
import android.widget.ImageView
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.android.resources.NightMode
import com.shammapps.xama.R
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Rule
import org.junit.Test

class MeLogoScreenshotTest {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 1080,
            screenHeight = 1920,
            density = Density.XXHIGH,
            nightMode = NightMode.NIGHT,
        ),
        theme = "Theme.Xama",
    )

    @Test
    fun mePageShowsOnlyTheCurrentLogo() {
        val profile = LayoutInflater.from(paparazzi.context).inflate(R.layout.panel_profile, null)
        val logo = profile.findViewById<ImageView>(R.id.profileLogo)
        assertEquals(true, logo.drawable != null)
        assertNull(logo.background)
        paparazzi.snapshot(profile, "me_logo")
    }
}
