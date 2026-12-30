package com.shammapps.xama.data

import java.security.MessageDigest

/** Pure receipt-file rules. No key bytes are stored, only a SHA-256 of the .shammkey file. */
object ReceiptLedger {
    const val FORMAT = "xama-receipts"
    const val VERSION = 1
    const val MAX = 500
    const val FILE_NAME = "xama-receipts.json"

    data class Receipt(
        val videoId: String = "",
        val keySha256: String = "",
        val vidSize: Long = 0,
        val receivedAtUtc: String = "",
    )

    data class FileDoc(
        val format: String = FORMAT,
        val version: Int = VERSION,
        val receipts: List<Receipt> = emptyList(),
    )

    fun sha256Hex(bytes: ByteArray): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(bytes)
        return digest.joinToString("") { "%02x".format(it) }
    }

    fun keyOf(receipt: Receipt): String = receipt.videoId + "\n" + receipt.keySha256.lowercase()

    /** Adds [incoming] when that videoId+keySha256 is new. Keeps the newest [MAX] receipts. */
    fun append(existing: List<Receipt>, incoming: Receipt): List<Receipt> {
        if (incoming.videoId.isBlank() || incoming.keySha256.length != 64) return existing
        val key = keyOf(incoming)
        if (existing.any { keyOf(it) == key }) return existing
        val next = existing + incoming.copy(keySha256 = incoming.keySha256.lowercase())
        return if (next.size <= MAX) next else next.takeLast(MAX)
    }
}
