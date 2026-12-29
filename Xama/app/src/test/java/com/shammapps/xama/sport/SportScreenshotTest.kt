package com.shammapps.xama.sport

import android.view.ViewGroup
import android.widget.LinearLayout
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.shammapps.xama.ui.SportPanel
import org.junit.Rule
import org.junit.Test

class SportScreenshotTest {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 1080,
            screenHeight = 2400,
            density = Density.XXHIGH,
        ),
        theme = "Theme.Xama",
        maxPercentDifference = 0.1,
    )

    @Test
    fun fixturesEnglish() = snap("Fixtures", SportLang.EN, "sport_fixtures_en")

    @Test
    fun fixturesTigrinya() = snap("Fixtures", SportLang.TI, "sport_fixtures_ti")

    @Test
    fun tableTigrinya() = snap("Table", SportLang.TI, "sport_table_ti")

    @Test
    fun newsEnglish() = snap("News", SportLang.EN, "sport_news_en")

    @Test
    fun newsTigrinya() = snap("News", SportLang.TI, "sport_news_ti")

    @Test
    fun statsEnglish() = snap("Stats", SportLang.EN, "sport_stats_en")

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
