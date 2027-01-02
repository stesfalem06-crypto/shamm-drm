package com.shammapps.xama.share

import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.ByteArrayInputStream

class ShareLineTest {
    @Test
    fun readLineKeepsUtf8Names() {
        val raw = "ሰላም.mp4\n".toByteArray(Charsets.UTF_8)
        assertEquals("ሰላም.mp4", ShareProto.readLine(ByteArrayInputStream(raw)))
    }
}
