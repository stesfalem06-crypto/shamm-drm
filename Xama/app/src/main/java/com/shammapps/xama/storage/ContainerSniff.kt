package com.shammapps.xama.storage

/** Cheap container sniff for files whose extension is missing or wrong. */
object ContainerSniff {
    fun isMedia(header: ByteArray): Boolean {
        if (header.size < 12) return false
        if (header[4] == 'f'.code.toByte() && header[5] == 't'.code.toByte() && header[6] == 'y'.code.toByte() && header[7] == 'p'.code.toByte()) return true
        if (header[0] == 0x1A.toByte() && header[1] == 0x45.toByte() && header[2] == 0xDF.toByte() && header[3] == 0xA3.toByte()) return true
        if (header[0] == 'R'.code.toByte() && header[1] == 'I'.code.toByte() && header[2] == 'F'.code.toByte() && header[3] == 'F'.code.toByte()) return true
        if (header[0] == 'F'.code.toByte() && header[1] == 'L'.code.toByte() && header[2] == 'V'.code.toByte()) return true
        if (header[0] == 'O'.code.toByte() && header[1] == 'g'.code.toByte() && header[2] == 'g'.code.toByte() && header[3] == 'S'.code.toByte()) return true
        if (header[0] == 0x30.toByte() && header[1] == 0x26.toByte() && header[2] == 0xB2.toByte() && header[3] == 0x75.toByte()) return true
        if (header[0] == 0x00.toByte() && header[1] == 0x00.toByte() && header[2] == 0x01.toByte() && (header[3] == 0xBA.toByte() || header[3] == 0xB3.toByte())) return true
        if (header[0] == 0x47.toByte()) return true
        return false
    }
}
