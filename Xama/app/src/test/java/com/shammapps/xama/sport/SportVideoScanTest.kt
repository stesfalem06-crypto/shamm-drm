package com.shammapps.xama.sport

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SportVideoScanTest {
    @Test
    fun smartFoldersAssignKindAndLeagueSubfolder() {
        val highlight = SportVideoScan.classify(
            "/sdcard/Download/Xama/Sport/Highlights/Premier League/Arsenal_vs_Chelsea.mp4",
            "Arsenal_vs_Chelsea.mp4",
        )!!
        assertEquals(SportVideoScan.HIGHLIGHTS, highlight.kind)
        assertEquals("Premier League", highlight.league)
        assertEquals("Arsenal vs Chelsea", highlight.title)

        val reel = SportVideoScan.classify(
            "/storage/emulated/0/Android/media/com.shammapps.xama/sport/reels/Champions League/goal.mp4",
            "goal.mp4",
        )!!
        assertEquals(SportVideoScan.REELS, reel.kind)
        assertEquals("Champions League", reel.league)
    }

    @Test
    fun filenameTagsWorkAnywhereAndTitlesAreCleaned() {
        val tagged = SportVideoScan.classify(
            "/sdcard/WhatsApp/clip.mp4",
            "[SPORT-HL][PL] Arsenal vs Chelsea Full Highlights.mp4",
        )!!
        assertEquals(SportVideoScan.HIGHLIGHTS, tagged.kind)
        assertEquals("Premier League", tagged.league)
        assertEquals("Arsenal vs Chelsea Full Highlights", tagged.title)

        assertEquals(SportVideoScan.REELS, SportVideoScan.classify("/x/a.mp4", "[SREEL][UCL] Goal.mp4")!!.kind)
        assertEquals("Champions League", SportVideoScan.classify("/x/a.mp4", "[SPORT-REEL][UCL] Goal.mp4")!!.league)
        assertEquals(SportVideoScan.NEWS, SportVideoScan.classify("/x/a.mp4", "[SPORT-NEWS][LALIGA] Preview.mp4")!!.kind)
        assertNull(SportVideoScan.classify("/sdcard/Movies/holiday.mp4", "holiday.mp4"))
    }

    @Test
    fun duplicatePathOrTagAppearsOnce() {
        val a = SportVideo("One", "/sport/Highlights/a.mp4", "content://1", "Premier League", SportVideoScan.HIGHLIGHTS)
        val b = SportVideo("One", "/sport/Highlights/a.mp4", null, "Premier League", SportVideoScan.HIGHLIGHTS)
        assertEquals(1, SportVideoScan.dedupe(listOf(a, b)).size)
    }
}
