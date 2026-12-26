package com.shammapps.xama.data

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class FeedbackFormatTest {

    @Test
    fun roundTripKeepsMovieAndPhoneIdentity() {
        val doc = FeedbackFormat.FileDoc(
            deviceId = "abc123",
            model = "SM-A515F",
            manufacturer = "samsung",
            appVersion = "0.5.6",
            updatedAtUtc = "2026-12-21T12:00:00Z",
            items = listOf(
                FeedbackFormat.Item(
                    videoId = "vid-1",
                    fileName = "movie.mp4",
                    title = "Movie One",
                    rating = 4,
                    ratedAtUtc = "2026-12-21T12:00:00Z",
                    liked = true,
                    comments = listOf(
                        FeedbackFormat.Comment("c1", "Great film", "2026-12-21T12:01:00Z"),
                    ),
                )
            ),
        )
        val parsed = FeedbackFormat.parse(FeedbackFormat.toJson(doc))
        assertNotNull(parsed)
        assertEquals("xama-feedback", parsed!!.format)
        assertEquals(1, parsed.version)
        assertEquals("abc123", parsed.deviceId)
        assertEquals("vid-1", parsed.items[0].videoId)
        assertEquals("movie.mp4", parsed.items[0].fileName)
        assertEquals("Movie One", parsed.items[0].title)
        assertEquals(4, parsed.items[0].rating)
        assertEquals("Great film", parsed.items[0].comments[0].text)
        assertTrue(parsed.items[0].liked)
    }

    @Test
    fun rejectsUnknownFormatAndClampsRating() {
        assertNull(FeedbackFormat.parse("""{"format":"other","version":1,"items":[]}"""))
        val parsed = FeedbackFormat.parse(
            """{"format":"xama-feedback","version":1,"deviceId":"d","items":[{"videoId":"v","rating":9,"comments":[{"id":"","text":"x"},{"id":"c1","text":" ok "}]}]}"""
        )
        assertNotNull(parsed)
        assertEquals(5, parsed!!.items[0].rating)
        assertEquals(1, parsed.items[0].comments.size)
        assertEquals("ok", parsed.items[0].comments[0].text)
    }

    @Test
    fun upsertReplacesSameVideoAndSidecarNameUsesFileName() {
        val a = FeedbackFormat.FileDoc(items = listOf(FeedbackFormat.Item(videoId = "v", title = "A", rating = 2)))
        val b = FeedbackFormat.upsert(a, FeedbackFormat.Item(videoId = "v", title = "A", rating = 5))
        assertEquals(1, b.items.size)
        assertEquals(5, b.items[0].rating)
        assertEquals("clip.mp4.xama-feedback.json", FeedbackFormat.sidecarName("clip.mp4"))
    }
}
