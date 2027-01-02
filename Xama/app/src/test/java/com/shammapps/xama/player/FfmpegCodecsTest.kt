package com.shammapps.xama.player

import androidx.media3.common.Format
import androidx.media3.common.MimeTypes
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class FfmpegCodecsTest {
    @Test
    fun mapsAudioAndVideoMimeTypesToBundledDecoders() {
        assertEquals("eac3", FfmpegCodecs.audioDecoder(Format.Builder().setSampleMimeType(MimeTypes.AUDIO_E_AC3).build()))
        assertEquals("dca", FfmpegCodecs.audioDecoder(Format.Builder().setSampleMimeType(MimeTypes.AUDIO_DTS).build()))
        assertEquals("hevc", FfmpegCodecs.videoDecoder(Format.Builder().setSampleMimeType(MimeTypes.VIDEO_H265).build()))
        assertEquals("av1", FfmpegCodecs.videoDecoder(Format.Builder().setSampleMimeType(MimeTypes.VIDEO_AV1).build()))
        assertEquals("mpeg4", FfmpegCodecs.videoDecoder(Format.Builder().setSampleMimeType(MimeTypes.VIDEO_MP4V).build()))
        assertNull(FfmpegCodecs.videoDecoder(Format.Builder().setSampleMimeType("video/unknown").build()))
    }
}
