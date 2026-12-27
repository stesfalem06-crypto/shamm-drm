package com.shammapps.xama.player

import android.net.Uri
import androidx.media3.common.C
import androidx.media3.datasource.BaseDataSource
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DataSpec
import com.shammapps.xama.crypto.NativeCrypto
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
) : BaseDataSource(true) {

    private var file: RandomAccessFile? = null
    private var uri: Uri? = null
    private var bytesRemaining: Long = 0
    private var streamPosition: Long = 0
    private var scratch = ByteArray(0)

    override fun open(dataSpec: DataSpec): Long {
        uri = dataSpec.uri
        val f = RandomAccessFile(dataSpec.uri.path, "r")
        file = f
        f.seek(dataSpec.position)
        streamPosition = dataSpec.position
        bytesRemaining = if (dataSpec.length != C.LENGTH_UNSET.toLong())
            dataSpec.length else f.length() - dataSpec.position
        transferInitializing(dataSpec)
        transferStarted(dataSpec)
        return bytesRemaining
    }

    override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
        if (bytesRemaining == 0L) return C.RESULT_END_OF_INPUT
        val toRead = CtrSeek.clampRead(length, bytesRemaining)
        if (toRead == 0) return C.RESULT_END_OF_INPUT
        if (scratch.size != toRead) scratch = ByteArray(toRead)

        val read = file!!.read(scratch, 0, toRead)
        if (read == -1) return C.RESULT_END_OF_INPUT
        if (read != scratch.size) scratch = scratch.copyOf(read)

        val rc = NativeCrypto.shamm_ctr_crypt(
            contentKey, NativeCrypto.KEY_LEN,
            iv, NativeCrypto.IV_LEN,
            streamPosition,
            scratch, read
        )
        if (rc != 0) throw java.io.IOException("Decryption failed (code $rc) - file may be corrupted.")

        System.arraycopy(scratch, 0, buffer, offset, read)
        streamPosition += read
        bytesRemaining -= read
        bytesTransferred(read)
        return read
    }

    override fun getUri(): Uri? = uri

    override fun close() {
        file?.close()
        file = null
        scratch.fill(0)
        scratch = ByteArray(0)
        transferEnded()
    }
}
