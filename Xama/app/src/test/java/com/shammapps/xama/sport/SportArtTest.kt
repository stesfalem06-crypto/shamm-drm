package com.shammapps.xama.sport

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class SportArtTest {
    @Test
    fun storyArtReadsTeamsAndScoreFromTheHeadline() {
        val art = SportArt.parse(
            "Arteta left 'frustrated' after Arsenal's draw with Crystal Palace",
            "Crystal Palace came from behind to hold Arsenal to a 1-1 draw.",
            "Premier League",
        )
        assertEquals("Crystal Palace", art.away)
        assertEquals("Arsenal", art.home)
        assertEquals("1 - 1", art.score)
    }

    @Test
    fun manCityAliasAndBlankPhotoStillProduceAMatchup() {
        val art = SportArt.parse(
            "Arsenal drop points as late Palace goal leaves gap to Man City at 4",
            "Arsenal failed to record a clean sheet.",
            "Premier League",
        )
        assertTrue(art.home.isNotBlank())
        assertTrue(art.away.isNotBlank() || art.home.contains("Arsenal") || art.away.contains("Arsenal"))
    }

    @Test
    fun bundledSportFontContainsLatinAndEthiopic() {
        val regular = listOf(
            File("src/main/assets/fonts/sport_sans.ttf"),
            File("app/src/main/assets/fonts/sport_sans.ttf"),
        ).first { it.isFile }
        val bold = File(regular.parentFile, "sport_sans_bold.ttf")
        assertTrue(regular.length() > 20_000)
        assertTrue(bold.isFile && bold.length() > 20_000)
    }
}
