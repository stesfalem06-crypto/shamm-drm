package com.shammapps.xama.sport

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class SportLangTest {
    @Test
    fun tigrinyaStringsCoverSportChromeAndAvoidAmharicMatchWord() {
        assertEquals("ስፖርት", SportLang.t(true, "sport"))
        assertEquals("ገጽ ስፖርት", SportLang.t(true, "sport_page"))
        assertEquals("ጸወታታት", SportLang.t(true, "section_Fixtures"))
        assertEquals("ዜና", SportLang.t(true, "section_News"))
        assertEquals("ሰንጠረዥ", SportLang.t(true, "section_Table"))
        assertEquals("ሙሉእ ግዜ", SportLang.status(true, "Full time"))
        assertEquals("ዝመጽእ", SportLang.status(true, "Upcoming"))
        assertEquals("Sport", SportLang.t(false, "sport"))
        assertFalse(SportLang.t(true, "section_Fixtures").contains("ጨዋታ"))
        assertFalse(SportLang.t(true, "search").contains("ቡድን"))
    }

    @Test
    fun datesAndWeekdaysTranslateInTigrinya() {
        assertEquals("ቀዳም 26 ታሕሳስ 15:30", SportLang.kickoff(true, "Sat 26 Dec 15:30"))
        assertEquals("Sat 26 Dec · 15:30", SportLang.kickoff(false, "Sat 26 Dec 15:30"))
        assertEquals("28 ታሕሳስ 2026", SportLang.newsDate(true, "2026-12-28"))
        assertEquals("28 Dec 2026", SportLang.newsDate(false, "2026-12-28"))
        assertEquals("15:30", SportLang.kickoffTime("Sat 26 Dec 15:30"))
        assertEquals("ሰኑይ 21 ታሕሳስ 23:00", SportLang.kickoff(true, "Mon 21 Dec 23:00"))
    }

    @Test
    fun clubAndLeagueNamesUseGeezInTigrinyaMode() {
        assertEquals("ኣርሰናል", SportNames.club("Arsenal", true))
        assertEquals("Arsenal", SportNames.club("Arsenal", false))
        assertEquals("ፕሪሚየር ሊግ", SportNames.league("Premier League", true))
        assertEquals("ማንቸስተር ሲቲ", SportNames.club("Manchester City", true))
        assertEquals("ኤስፐራንስ ቱኒስ (ጉጅለ A)", SportNames.club("Esperance Sportive de Tunis (Grp A)", true))
        assertEquals("ካፍ", SportNames.league("CAF", true))
    }

    @Test
    fun searchMatchesEnglishAndTigrinyaNames() {
        assertTrue(SportLang.matches("arsenal", "Arsenal", "Chelsea"))
        assertTrue(SportLang.matches("ኣርሰናል", "Arsenal", "Chelsea"))
        assertTrue(SportLang.matches("ፕሪሚየር", "Premier League"))
        assertTrue(SportLang.matches("ሙሉእ", SportLang.status(true, "Full time")))
        assertFalse(SportLang.matches("liverpool", "Arsenal", "Chelsea"))
    }

    @Test
    fun newsFallsBackToEnglishWhenTigrinyaFieldsAreBlank() {
        val englishOnly = SportNews(title = "Hello", body = "World")
        assertEquals("Hello", SportLang.headline(englishOnly, true))
        assertEquals("World", SportLang.story(englishOnly, true))
        val both = SportNews(title = "Hello", body = "World", titleTi = "ሰላም", bodyTi = "ዓለም")
        assertEquals("ሰላም", SportLang.headline(both, true))
        assertEquals("ዓለም", SportLang.story(both, true))
        assertEquals("Hello", SportLang.headline(both, false))
    }

    @Test
    fun predictionsSectionNormalizesAwayAndDetectionKeysStayCanonical() {
        assertEquals(SportSections.FIXTURES, SportSections.normalize("Predictions"))
        assertEquals(SportSections.NEWS, SportSections.normalize("News"))
        assertEquals("highlights", SportVideoScan.HIGHLIGHTS)
        assertEquals("reels", SportVideoScan.REELS)
        assertEquals("news", SportVideoScan.NEWS)
        assertFalse(SportSections.all.contains("Predictions"))
    }
}
