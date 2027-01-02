package com.shammapps.xama.sport

import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.LinearLayout
import app.cash.paparazzi.DeviceConfig
import app.cash.paparazzi.Paparazzi
import com.android.resources.Density
import com.shammapps.xama.ui.SportPanel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertSame
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test

class SportSearchFocusTest {
    @get:Rule
    val paparazzi = Paparazzi(
        deviceConfig = DeviceConfig.PIXEL_5.copy(
            screenWidth = 1080,
            screenHeight = 1920,
            density = Density.XXHIGH,
        ),
        theme = "Theme.Xama",
    )

    @Test
    fun englishTypingKeepsTheSameFocusedSearchField() {
        assertTypingKeepsFocus(SportLang.EN, listOf("a", "ar", "ars", "arse"))
    }

    @Test
    fun tigrinyaTypingKeepsTheSameFocusedSearchField() {
        assertTypingKeepsFocus(SportLang.TI, listOf("ኣ", "ኣር", "ኣርሰ", "ኣርሰናል"))
    }

    private fun assertTypingKeepsFocus(lang: String, steps: List<String>) {
        SportLang.set(paparazzi.context, lang)
        SportPanel.query = ""
        val panel = LinearLayout(paparazzi.context).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
        }
        SportPanel.bind(paparazzi.context, panel, "Fixtures", "All") { _, _ -> }
        paparazzi.snapshot(panel, "sport_search_focus_${lang}_start")
        val search = SportPanel.searchField(panel) as EditText
        search.requestFocus()
        assertTrue(search.parent != null)
        assertTrue(search.hasFocus())
        for (step in steps) {
            search.text?.replace(0, search.text?.length ?: 0, step)
            search.setSelection(step.length)
            SportPanel.bind(paparazzi.context, panel, "Fixtures", "All") { _, _ -> }
            val again = SportPanel.searchField(panel) as EditText
            assertSame(search, again)
            assertTrue(again.parent === panel || again.parent?.parent === panel || again.rootView != null)
            assertTrue(again.parent != null)
            assertTrue(again.hasFocus())
            assertEquals(step, again.text.toString())
            assertEquals(step.length, again.selectionStart)
            paparazzi.snapshot(panel, "sport_search_focus_${lang}_${step.length}")
            assertSame(search, SportPanel.searchField(panel))
            assertTrue(search.parent != null)
        }
    }

    private fun attach(panel: View) {
        val width = View.MeasureSpec.makeMeasureSpec(1080, View.MeasureSpec.EXACTLY)
        val height = View.MeasureSpec.makeMeasureSpec(1920, View.MeasureSpec.EXACTLY)
        panel.measure(width, height)
        panel.layout(0, 0, 1080, 1920)
    }
}
