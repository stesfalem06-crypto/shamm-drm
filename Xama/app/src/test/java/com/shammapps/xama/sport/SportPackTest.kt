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
    fun optionalTigrinyaNewsFieldsParseAndOldPacksStillLoad() {
        val withTi = Gson().fromJson(
            """{"format":"xama-sport","news":[{"title":"Hello","body":"World","titleTi":"ሰላም","bodyTi":"ዓለም","image":"a.jpg"}]}""",
            SportPack::class.java,
        )
        assertEquals("ሰላም", withTi.news[0].titleTi)
        assertEquals("a.jpg", withTi.news[0].image)
        val old = Gson().fromJson(
            """{"format":"xama-sport","news":[{"title":"Hello","body":"World"}],"predictions":[{"id":"fx1","home":"A","away":"B"}]}""",
            SportPack::class.java,
        )
        assertEquals("", old.news[0].titleTi)
        assertEquals("Hello", SportLang.headline(old.news[0], true))
        assertEquals(1, old.predictions.size)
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

    @Test
    fun bundledDecember28PackParsesAllSevenLeagues() {
        val file = listOf(
            java.io.File("src/main/assets/sport-pack-sample.json"),
            java.io.File("app/src/main/assets/sport-pack-sample.json"),
        ).first { it.isFile }
        val pack = Gson().fromJson(file.readText(), SportPack::class.java)
        assertEquals("xama-sport", pack.format)
        assertEquals(1, pack.version)
        assertEquals(84, pack.fixtures.size)
        assertEquals(76, pack.table.size)
        assertEquals(35, pack.stats.size)
        assertEquals(11, pack.news.size)
        assertEquals(10, pack.predictions.size)
        assertTrue(pack.news.all { it.titleTi.isNotBlank() && it.bodyTi.isNotBlank() })
        assertTrue(pack.news.none { it.titleTi.contains("ንጋግ") || it.bodyTi.contains("ንጋግ") })
        assertTrue(pack.news[0].bodyTi.contains("1-1"))
        assertTrue(pack.news[1].titleTi.contains("4 ነጥቢ"))
        assertTrue(pack.news.all { it.title.isNotBlank() && it.body.isNotBlank() })
        assertEquals(
            listOf("Premier League", "Champions League", "La Liga", "Serie A", "Bundesliga", "Ligue 1", "CAF"),
            SportLeagues.present(pack),
        )
        assertTrue(pack.stats.all { it.goals >= 0 && it.appearances >= 0 })
    }
}
