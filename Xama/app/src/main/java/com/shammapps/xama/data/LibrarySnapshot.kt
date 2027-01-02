package com.shammapps.xama.data

import android.content.Context
import com.google.gson.Gson
import com.google.gson.reflect.TypeToken
import java.io.File

/** Last successful library list, so a cold start can show videos before the next scan finishes. */
object LibrarySnapshot {
    private const val FILE = "library_snapshot.json"
    private val gson = Gson()
    private val type = object : TypeToken<List<LocalVideo>>() {}.type

    fun load(context: Context): List<LocalVideo> {
        val f = File(context.filesDir, FILE)
        if (!f.exists() || f.length() == 0L) return emptyList()
        return try {
            com.shammapps.xama.privatefolder.PrivateStore.filterPublic(
                context,
                gson.fromJson<List<LocalVideo>>(f.readText(), type).orEmpty(),
            )
        } catch (_: Exception) {
            emptyList()
        }
    }

    fun save(context: Context, items: List<LocalVideo>) {
        try {
            val tmp = File(context.filesDir, "$FILE.tmp")
            tmp.writeText(gson.toJson(items))
            tmp.renameTo(File(context.filesDir, FILE))
        } catch (_: Exception) {
        }
    }
}
