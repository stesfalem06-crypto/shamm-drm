package com.shammapps.xama.sport

import android.view.ViewGroup
import android.widget.LinearLayout
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.android.resources.NightMode
import com.shammapps.xama.ui.SportPanel
import org.junit.Rule
import org.junit.Test

class SportScreenshotDarkTest {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 1080,
            screenHeight = 2400,
            density = Density.XXHIGH,
            nightMode = NightMode.NIGHT,
        ),
        theme = "Theme.Xama",
        maxPercentDifference = 0.1,
    )

    @Test
    fun newsDarkEnglish() = snap("News", SportLang.EN, "sport_news_dark_en")

    @Test
    fun fixturesDarkTigrinya() = snap("Fixtures", SportLang.TI, "sport_fixtures_dark_ti")

    private fun snap(section: String, lang: String, name: String) {
        SportLang.set(paparazzi.context, lang)
        SportPanel.query = ""
        val panel = LinearLayout(paparazzi.context).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
        }
        SportPanel.bind(paparazzi.context, panel, section, "All") { _, _ -> }
        paparazzi.snapshot(panel, name)
    }
}
