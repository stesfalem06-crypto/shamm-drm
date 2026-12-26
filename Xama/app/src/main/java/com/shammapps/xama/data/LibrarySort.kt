package com.shammapps.xama.data

/** Natural, case-insensitive name order so "Clip 2" comes before "Clip 10". */
object LibrarySort {
    fun nameOf(video: LocalVideo): String =
        video.title.ifBlank { video.displayName }.ifBlank { video.filePath.substringAfterLast('/') }

    fun compareNames(a: String, b: String): Int {
        val left = chunks(a)
        val right = chunks(b)
        val n = minOf(left.size, right.size)
        for (i in 0 until n) {
            val c = compareChunk(left[i], right[i])
            if (c != 0) return c
        }
        return left.size.compareTo(right.size)
    }

    fun videos(list: List<LocalVideo>, byName: Boolean, date: Boolean, size: Boolean, descending: Boolean): List<LocalVideo> {
        val sorted = when {
            byName -> list.sortedWith { a, b -> compareNames(nameOf(a), nameOf(b)) }
            date -> list.sortedBy { it.dateAddedSec }
            size -> list.sortedBy { it.sizeBytes }
            else -> list.sortedBy { it.durationMs }
        }
        return if (descending) sorted.reversed() else sorted
    }

    private fun chunks(value: String): List<String> {
        val out = ArrayList<String>()
        val s = value.lowercase()
        var i = 0
        while (i < s.length) {
            val digit = s[i].isDigit()
            val start = i
            i++
            while (i < s.length && s[i].isDigit() == digit) i++
            out.add(s.substring(start, i))
        }
        return out
    }

    private fun compareChunk(a: String, b: String): Int {
        val aNum = a.toLongOrNull()
        val bNum = b.toLongOrNull()
        return if (aNum != null && bNum != null) aNum.compareTo(bNum) else a.compareTo(b)
    }
}
