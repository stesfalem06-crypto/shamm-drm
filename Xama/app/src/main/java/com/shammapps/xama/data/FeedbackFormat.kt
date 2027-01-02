package com.shammapps.xama.data

import com.google.gson.Gson
import com.google.gson.GsonBuilder
import com.google.gson.annotations.SerializedName

/**
 * Offline ratings/comments file written by Xama and read by X Seller.
 * Documented in docs/FEEDBACK.md. Pure Kotlin + Gson so unit tests can run on the JVM.
 */
object FeedbackFormat {
    const val FORMAT = "xama-feedback"
    const val VERSION = 1
    const val FILE_NAME = "xama-feedback.json"
    const val FILE_NAME_DOT = ".xama-feedback.json"
    const val SIDECAR_SUFFIX = ".xama-feedback.json"
    const val MAX_COMMENT = 1000

    private val gson: Gson = GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create()

    data class Comment(
        @SerializedName("id") val id: String = "",
        @SerializedName("text") val text: String = "",
        @SerializedName("createdAtUtc") val createdAtUtc: String = "",
    )

    data class Item(
        @SerializedName("videoId") val videoId: String = "",
        @SerializedName("fileName") val fileName: String = "",
        @SerializedName("title") val title: String = "",
        @SerializedName("rating") val rating: Int = 0,
        @SerializedName("ratedAtUtc") val ratedAtUtc: String = "",
        @SerializedName("liked") val liked: Boolean = false,
        @SerializedName("favorite") val favorite: Boolean = false,
        @SerializedName("comments") val comments: List<Comment> = emptyList(),
    )

    data class FileDoc(
        @SerializedName("format") val format: String = FORMAT,
        @SerializedName("version") val version: Int = VERSION,
        @SerializedName("deviceId") val deviceId: String = "",
        @SerializedName("model") val model: String = "",
        @SerializedName("manufacturer") val manufacturer: String = "",
        @SerializedName("app") val app: String = "xama",
        @SerializedName("appVersion") val appVersion: String = "",
        @SerializedName("updatedAtUtc") val updatedAtUtc: String = "",
        @SerializedName("items") val items: List<Item> = emptyList(),
    )

    fun toJson(doc: FileDoc): String = gson.toJson(doc)

    fun parse(json: String?): FileDoc? {
        if (json.isNullOrBlank()) return null
        return try {
            val doc = gson.fromJson(json.trimStart('\uFEFF'), FileDoc::class.java) ?: return null
            if (doc.format.isNotBlank() && doc.format != FORMAT) return null
            if (doc.version > VERSION) return null
            doc.copy(
                format = FORMAT,
                version = if (doc.version <= 0) VERSION else doc.version,
                items = doc.items.mapNotNull { sanitize(it) },
            )
        } catch (_: Exception) {
            null
        }
    }

    fun sanitize(item: Item): Item? {
        val id = item.videoId.trim()
        if (id.isEmpty()) return null
        val rating = item.rating.coerceIn(0, 5)
        val comments = item.comments.mapNotNull { c ->
            val text = c.text.trim().take(MAX_COMMENT)
            val cid = c.id.trim()
            if (cid.isEmpty() || text.isEmpty()) null
            else c.copy(id = cid, text = text)
        }.distinctBy { it.id }
        return item.copy(
            videoId = id,
            fileName = item.fileName.trim(),
            title = item.title.trim(),
            rating = rating,
            comments = comments,
        )
    }

    fun upsert(doc: FileDoc, item: Item): FileDoc {
        val clean = sanitize(item) ?: return doc
        val rest = doc.items.filter { it.videoId != clean.videoId }
        return doc.copy(items = rest + clean)
    }

    fun find(doc: FileDoc, videoId: String): Item? = doc.items.firstOrNull { it.videoId == videoId }

    fun sidecarName(fileName: String): String {
        val base = fileName.trim().ifBlank { "video" }
        return base + SIDECAR_SUFFIX
    }
}
