package com.shammapps.xama.sport

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class SportCrestTest {
    @Test
    fun knownClubsKeepStableMonogramsAndUnknownClubsStillGetACrest() {
        assertEquals("ARS", SportCrest.monogram("Arsenal"))
        assertEquals("MCI", SportCrest.monogram("Manchester City"))
        assertEquals("RMA", SportCrest.monogram("Real Madrid"))
        assertEquals("HUL", SportCrest.monogram("Hull City"))
        assertEquals("LEE", SportCrest.monogram("Leeds United"))
        assertEquals("CRY", SportCrest.monogram("Crystal Palace"))
        assertEquals("BHA", SportCrest.monogram("Brighton & Hove Albion"))
        assertEquals("CHE", SportCrest.monogram("Chelsea"))
        assertEquals("MUN", SportCrest.monogram("Manchester United"))
        assertTrue(SportCrest.monogram("Some New Club").length in 2..3)
        val a = SportCrest.style("Some New Club")
        val b = SportCrest.style("Some New Club")
        assertEquals(a.primary, b.primary)
        assertTrue(a.primary != SportCrest.style("Another Club").primary || a.secondary != SportCrest.style("Another Club").secondary)
    }
}
