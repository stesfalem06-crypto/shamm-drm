package com.shammapps.xama.privatefolder

import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.SecretKeyFactory
import javax.crypto.spec.PBEKeySpec

/** Salted PIN / recovery hashing. Secrets are never stored in plaintext. */
object PrivatePin {
    private const val ITERATIONS = 12_000
    private const val KEY_BITS = 256

    fun newSalt(): ByteArray = ByteArray(16).also { SecureRandom().nextBytes(it) }

    fun hash(secret: String, salt: ByteArray): String {
        val spec = PBEKeySpec(secret.toCharArray(), salt, ITERATIONS, KEY_BITS)
        val bytes = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).encoded
        return bytes.joinToString("") { "%02x".format(it) }
    }

    fun verify(secret: String, saltHex: String, hashHex: String): Boolean {
        if (saltHex.isBlank() || hashHex.isBlank()) return false
        return try {
            if (saltHex.length % 2 != 0) return false
            val salt = saltHex.chunked(2).map { it.toInt(16).toByte() }.toByteArray()
            val actual = hash(secret, salt)
            MessageDigest.isEqual(actual.toByteArray(), hashHex.lowercase().toByteArray())
        } catch (_: Exception) {
            false
        }
    }

    fun normalizeAnswer(answer: String): String = answer.trim().lowercase()

    fun isFourDigitPin(pin: String): Boolean = pin.length == 4 && pin.all { it.isDigit() }

    fun toHex(bytes: ByteArray): String = bytes.joinToString("") { "%02x".format(it) }
}
