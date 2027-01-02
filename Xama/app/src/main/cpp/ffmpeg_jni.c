#include <jni.h>
#include <stdlib.h>
#include <string.h>
#include <libavcodec/avcodec.h>
#include <libavutil/channel_layout.h>
#include <libavutil/imgutils.h>
#include <libswresample/swresample.h>
#include <libswscale/swscale.h>

typedef struct {
    AVCodecContext *ctx;
    AVFrame *frame;
    AVPacket *packet;
    SwrContext *swr;
    struct SwsContext *sws;
} Session;

static const AVCodec *find_codec(const char *name) {
    return avcodec_find_decoder_by_name(name);
}

JNIEXPORT jlong JNICALL
Java_com_shammapps_xama_player_FfmpegNative_open(JNIEnv *env, jclass clazz, jstring codecName, jbyteArray extra) {
    const char *name = (*env)->GetStringUTFChars(env, codecName, NULL);
    const AVCodec *codec = find_codec(name);
    (*env)->ReleaseStringUTFChars(env, codecName, name);
    if (!codec) return 0;
    Session *s = calloc(1, sizeof(Session));
    s->ctx = avcodec_alloc_context3(codec);
    if (extra) {
        jsize n = (*env)->GetArrayLength(env, extra);
        s->ctx->extradata = av_mallocz(n + AV_INPUT_BUFFER_PADDING_SIZE);
        (*env)->GetByteArrayRegion(env, extra, 0, n, (jbyte *) s->ctx->extradata);
        s->ctx->extradata_size = n;
    }
    if (avcodec_open2(s->ctx, codec, NULL) < 0) {
        avcodec_free_context(&s->ctx);
        free(s);
        return 0;
    }
    s->frame = av_frame_alloc();
    s->packet = av_packet_alloc();
    return (jlong) (intptr_t) s;
}

JNIEXPORT void JNICALL
Java_com_shammapps_xama_player_FfmpegNative_close(JNIEnv *env, jclass clazz, jlong handle) {
    Session *s = (Session *) (intptr_t) handle;
    if (!s) return;
    if (s->swr) swr_free(&s->swr);
    if (s->sws) sws_freeContext(s->sws);
    av_packet_free(&s->packet);
    av_frame_free(&s->frame);
    avcodec_free_context(&s->ctx);
    free(s);
}

JNIEXPORT void JNICALL
Java_com_shammapps_xama_player_FfmpegNative_flush(JNIEnv *env, jclass clazz, jlong handle) {
    Session *s = (Session *) (intptr_t) handle;
    if (s && s->ctx) avcodec_flush_buffers(s->ctx);
}

/* Returns PCM S16 interleaved bytes, or empty if the packet produced no frame. */
JNIEXPORT jbyteArray JNICALL
Java_com_shammapps_xama_player_FfmpegNative_decodeAudio(JNIEnv *env, jclass clazz, jlong handle, jbyteArray input) {
    Session *s = (Session *) (intptr_t) handle;
    if (!s) return NULL;
    jsize n = input ? (*env)->GetArrayLength(env, input) : 0;
    av_packet_unref(s->packet);
    if (n > 0) {
        if (av_new_packet(s->packet, n) < 0) return NULL;
        (*env)->GetByteArrayRegion(env, input, 0, n, (jbyte *) s->packet->data);
    }
    if (avcodec_send_packet(s->ctx, n > 0 ? s->packet : NULL) < 0) return NULL;
    if (avcodec_receive_frame(s->ctx, s->frame) < 0) return (*env)->NewByteArray(env, 0);

    int channels = s->frame->ch_layout.nb_channels;
    if (channels <= 0) channels = 2;
    if (!s->swr) {
        AVChannelLayout out_layout;
        av_channel_layout_default(&out_layout, channels);
        swr_alloc_set_opts2(&s->swr, &out_layout, AV_SAMPLE_FMT_S16, s->frame->sample_rate,
                            &s->frame->ch_layout, s->frame->format, s->frame->sample_rate, 0, NULL);
        av_channel_layout_uninit(&out_layout);
        if (!s->swr || swr_init(s->swr) < 0) return NULL;
    }
    int out_samples = swr_get_out_samples(s->swr, s->frame->nb_samples);
    int out_bytes = out_samples * channels * 2;
    uint8_t *out = malloc(out_bytes);
    uint8_t *out_planes[1] = { out };
    int converted = swr_convert(s->swr, out_planes, out_samples, (const uint8_t **) s->frame->extended_data, s->frame->nb_samples);
    if (converted < 0) {
        free(out);
        return NULL;
    }
    int bytes = converted * channels * 2;
    jbyteArray result = (*env)->NewByteArray(env, bytes);
    (*env)->SetByteArrayRegion(env, result, 0, bytes, (jbyte *) out);
    free(out);
    return result;
}

JNIEXPORT jintArray JNICALL
Java_com_shammapps_xama_player_FfmpegNative_audioInfo(JNIEnv *env, jclass clazz, jlong handle) {
    Session *s = (Session *) (intptr_t) handle;
    jintArray info = (*env)->NewIntArray(env, 2);
    jint values[2] = { s && s->ctx ? s->ctx->sample_rate : 0, s && s->ctx ? s->ctx->ch_layout.nb_channels : 0 };
    (*env)->SetIntArrayRegion(env, info, 0, 2, values);
    return info;
}

/* Decodes one video packet into I420. Returns width<<16 | height, or 0. */
JNIEXPORT jint JNICALL
Java_com_shammapps_xama_player_FfmpegNative_decodeVideo(JNIEnv *env, jclass clazz, jlong handle, jbyteArray input, jbyteArray yuvOut) {
    Session *s = (Session *) (intptr_t) handle;
    if (!s || !input) return 0;
    jsize n = (*env)->GetArrayLength(env, input);
    av_packet_unref(s->packet);
    if (av_new_packet(s->packet, n) < 0) return 0;
    (*env)->GetByteArrayRegion(env, input, 0, n, (jbyte *) s->packet->data);
    if (avcodec_send_packet(s->ctx, s->packet) < 0) return 0;
    if (avcodec_receive_frame(s->ctx, s->frame) < 0) return 0;
    int w = s->frame->width;
    int h = s->frame->height;
    int need = w * h * 3 / 2;
    if ((*env)->GetArrayLength(env, yuvOut) < need) return 0;
    jbyte *dst = (*env)->GetByteArrayElements(env, yuvOut, NULL);
    s->sws = sws_getCachedContext(s->sws, w, h, s->frame->format, w, h, AV_PIX_FMT_YUV420P, SWS_BILINEAR, NULL, NULL, NULL);
    uint8_t *planes[3] = { (uint8_t *) dst, (uint8_t *) dst + w * h, (uint8_t *) dst + w * h + (w * h / 4) };
    int strides[3] = { w, w / 2, w / 2 };
    sws_scale(s->sws, (const uint8_t * const *) s->frame->data, s->frame->linesize, 0, h, planes, strides);
    (*env)->ReleaseByteArrayElements(env, yuvOut, dst, 0);
    return (w << 16) | (h & 0xffff);
}
