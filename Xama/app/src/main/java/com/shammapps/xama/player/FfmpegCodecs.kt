package com.shammapps.xama.player

import androidx.media3.common.Format
import androidx.media3.common.MimeTypes

/** Maps Media3 sample formats to the LGPL FFmpeg decoder names bundled in this app. */
@androidx.media3.common.util.UnstableApi
object FfmpegCodecs {
    fun audioDecoder(format: Format): String? = when (format.sampleMimeType) {
        MimeTypes.AUDIO_AC3 -> "ac3"
        MimeTypes.AUDIO_E_AC3, MimeTypes.AUDIO_E_AC3_JOC -> "eac3"
        MimeTypes.AUDIO_DTS, MimeTypes.AUDIO_DTS_HD -> "dca"
        MimeTypes.AUDIO_TRUEHD -> "truehd"
        MimeTypes.AUDIO_MPEG_L2 -> "mp2"
        MimeTypes.AUDIO_MPEG -> "mp3"
        MimeTypes.AUDIO_OPUS -> "opus"
        MimeTypes.AUDIO_VORBIS -> "vorbis"
        MimeTypes.AUDIO_FLAC -> "flac"
        MimeTypes.AUDIO_ALAC -> "alac"
        MimeTypes.AUDIO_AMR_NB -> "amrnb"
        MimeTypes.AUDIO_AMR_WB -> "amrwb"
        "audio/x-ms-wma" -> "wmav2"
        MimeTypes.AUDIO_RAW -> "pcm_s16le"
        MimeTypes.AUDIO_AAC -> "aac"
        else -> null
    }

    fun videoDecoder(format: Format): String? = when (format.sampleMimeType) {
        MimeTypes.VIDEO_H264 -> "h264"
        MimeTypes.VIDEO_H265 -> "hevc"
        MimeTypes.VIDEO_VP8 -> "vp8"
        MimeTypes.VIDEO_VP9 -> "vp9"
        MimeTypes.VIDEO_AV1 -> "av1"
        MimeTypes.VIDEO_MPEG2 -> "mpeg2video"
        MimeTypes.VIDEO_MP4V -> "mpeg4"
        MimeTypes.VIDEO_H263 -> "h263"
        MimeTypes.VIDEO_VC1 -> "vc1"
        "video/x-ms-wmv" -> "wmv3"
        "video/x-theora", MimeTypes.VIDEO_OGG -> "theora"
        else -> null
    }
}
