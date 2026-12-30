package com.shammapps.xama.player

import android.content.Context
import android.net.Uri
import android.os.ParcelFileDescriptor
import androidx.media3.common.C
import androidx.media3.datasource.BaseDataSource
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DataSpec
import com.shammapps.xama.crypto.NativeCrypto
import java.io.FileInputStream
import java.io.RandomAccessFile

/**
 * Feeds ExoPlayer decrypted bytes straight from an encrypted .shammvid file.
 * Plaintext stays in memory only. CTR seek uses the byte offset, so a jump
 * does not scan from the start of the file.
 */
@UnstableApi
class ShammDataSource(
    private val contentKey: ByteArray,
    private val iv: ByteArray,
    private val context: Context? = null,
) : BaseDataSource(true) {

    private var file: RandomAccessFile? = null
    private var stream: FileInputStream? = null
    private var pfd: ParcelFileDescriptor? = null
    private var uri: Uri? = null
    private var bytesRemaining: Long = 0
    private var streamPosition: Long = 0
    private var scratch = ByteArray(0)
    private var ahead = ByteArray(0)
    private var aheadPos = 0
    private var aheadLen = 0

    override fun open(dataSpec: DataSpec): Long {
        uri = dataSpec.uri
        val length: Long
        if (dataSpec.uri.scheme == "content" && context != null) {
            val opened = context.contentResolver.openFileDescriptor(dataSpec.uri, "r")
                ?: throw java.io.IOException("Protected file could not be opened.")
            pfd = opened
            val input = FileInputStream(opened.fileDescriptor)
            stream = input
            input.channel.position(dataSpec.position)
            val total = opened.statSize.takeIf { it >= 0 } ?: input.channel.size()
            length = (total - dataSpec.position).coerceAtLeast(0)
        } else {
            val path = dataSpec.uri.path ?: throw java.io.IOException("Protected file path missing.")
            val f = RandomAccessFile(path, "r")
            file = f
            f.seek(dataSpec.position)
            length = f.length() - dataSpec.position
        }
        streamPosition = dataSpec.position
        aheadPos = 0
        aheadLen = 0
        bytesRemaining = if (dataSpec.length != C.LENGTH_UNSET.toLong()) dataSpec.length else length
        transferInitializing(dataSpec)
        transferStarted(dataSpec)
        return bytesRemaining
    }

    override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
        if (bytesRemaining == 0L) return C.RESULT_END_OF_INPUT
        if (aheadPos >= aheadLen && !fillAhead()) return C.RESULT_END_OF_INPUT
        val toRead = minOf(length.toLong(), (aheadLen - aheadPos).toLong(), bytesRemaining).toInt()
        if (toRead <= 0) return C.RESULT_END_OF_INPUT
        System.arraycopy(ahead, aheadPos, buffer, offset, toRead)
        aheadPos += toRead
        streamPosition += toRead
        bytesRemaining -= toRead
        bytesTransferred(toRead)
        return toRead
    }

    /** One disk read and one decrypt serve the smaller reads ExoPlayer usually asks for. */
    private fun fillAhead(): Boolean {
        if (bytesRemaining <= 0L) return false
        val want = CtrSeek.clampRead(CtrSeek.MAX_READ, bytesRemaining)
        if (want <= 0) return false
        if (scratch.size < want) scratch = ByteArray(CtrSeek.MAX_READ)
        val read = file?.read(scratch, 0, want) ?: stream?.read(scratch, 0, want) ?: -1
        if (read <= 0) return false
        val rc = NativeCrypto.shamm_ctr_crypt(
            contentKey, NativeCrypto.KEY_LEN,
            iv, NativeCrypto.IV_LEN,
            streamPosition,
            scratch, read
        )
        if (rc != 0) throw java.io.IOException("Decryption failed (code $rc) - file may be corrupted.")
        if (ahead.size < read) ahead = ByteArray(CtrSeek.MAX_READ)
        System.arraycopy(scratch, 0, ahead, 0, read)
        aheadPos = 0
        aheadLen = read
        return true
    }

    override fun getUri(): Uri? = uri

    override fun close() {
        file?.close()
        file = null
        stream?.close()
        stream = null
        pfd?.close()
        pfd = null
        scratch.fill(0)
        scratch = ByteArray(0)
        ahead.fill(0)
        ahead = ByteArray(0)
        aheadPos = 0
        aheadLen = 0
        transferEnded()
    }
}
