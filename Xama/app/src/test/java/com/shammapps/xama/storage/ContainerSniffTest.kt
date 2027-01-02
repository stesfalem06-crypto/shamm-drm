package com.shammapps.xama.storage

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ContainerSniffTest {
    @Test
    fun recognizesCommonContainersWithoutTrustingTheExtension() {
        assertTrue(ContainerSniff.isMedia(byteArrayOf(0, 0, 0, 0x18, 'f'.code.toByte(), 't'.code.toByte(), 'y'.code.toByte(), 'p'.code.toByte(), 0, 0, 0, 0)))
        assertTrue(ContainerSniff.isMedia(byteArrayOf(0x1A, 0x45, 0xDF.toByte(), 0xA3.toByte(), 0, 0, 0, 0, 0, 0, 0, 0)))
        assertTrue(ContainerSniff.isMedia("RIFF....AVI ".toByteArray()))
        assertTrue(ContainerSniff.isMedia("FLV.........".toByteArray()))
        assertFalse(ContainerSniff.isMedia("not a media file".toByteArray()))
    }
}
