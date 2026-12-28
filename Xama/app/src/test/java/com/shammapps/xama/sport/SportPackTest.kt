package com.shammapps.xama.sport

import com.google.gson.Gson
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class SportPackTest {
    @Test
    fun samplePackParsesEverySection() {
        val json = """
            {"format":"xama-sport","version":1,"league":"Sample","fixtures":[{"id":"fx1","home":"A","away":"B"}],
             "news":[{"title":"Hello"}],"stats":[{"player":"P","goals":2}],
             "table":[{"pos":1,"team":"A","pts":3}],"predictions":[{"id":"fx1","home":"A","away":"B"}]}
        """.trimIndent()
        val pack = Gson().fromJson(json, SportPack::class.java)
        assertEquals("xama-sport", pack.format)
        assertEquals(1, pack.fixtures.size)
        assertEquals(1, pack.table.size)
        assertTrue(pack.predictions[0].home == "A")
    }

    @Test
    fun leagueChipsFollowLeaguesPresentInThePack() {
        val pack = SportPack(
            fixtures = listOf(
                SportFixture(id = "1", league = "CAF"),
                SportFixture(id = "2", league = "Premier League"),
            ),
            table = listOf(SportRow(team = "A", league = "La Liga")),
        )
        assertEquals(listOf("Premier League", "La Liga", "CAF"), SportLeagues.present(pack))
        assertTrue(SportLeagues.matches("CAF", "All", ""))
        assertTrue(SportLeagues.matches("CAF", "CAF", ""))
        assertTrue(!SportLeagues.matches("CAF", "Premier League", ""))
    }
}
