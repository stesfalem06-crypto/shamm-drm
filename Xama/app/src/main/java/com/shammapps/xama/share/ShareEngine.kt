package com.shammapps.xama.share

import android.content.Context
import com.shammapps.xama.data.LocalVideo
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.File
import java.io.InputStream
import java.io.OutputStream
import java.io.RandomAccessFile
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.SocketTimeoutException
import javax.net.SocketFactory

/**
 * Xama-to-Xama offline transfer over a local socket (local-only hotspot or same Wi-Fi).
 * Line protocol + raw bytes, resumable per file via byte offsets (receiver keeps *.part files).
 *
 *  R -> S  HELLO {"d":deviceId,"n":name,"c":code}
 *  S -> R  OK {"d":..,"n":..,"files":[{"n":name,"s":size,"g":"plain|protected"}]}   |  NO <reason>
 *  R -> S  GET <index> <offset>          S -> R  DATA <len>\n<bytes>
 *  R -> S  BYE
 */
object ShareProto {
    const val PORT = 47321

    fun readLine(inp: InputStream, max: Int = 2 * 1024 * 1024): String {
        val bytes = java.io.ByteArrayOutputStream()
        while (true) {
            val b = inp.read()
            if (b < 0) throw java.io.EOFException()
            if (b == '\n'.code) return bytes.toString(Charsets.UTF_8.name())
            bytes.write(b)
            if (bytes.size() > max) throw java.io.IOException("line too long")
        }
    }

    fun writeLine(out: OutputStream, s: String) {
        out.write((s + "\n").toByteArray(Charsets.UTF_8)); out.flush()
    }

    fun safeName(n: String): String = File(n).name.replace(Regex("[\\\\/:*?\"<>|\\u0000]"), "_").ifBlank { "file" }

    val PROTECTED_EXTS = setOf("shammvid", "shammkey", "shammthumb", "shammmeta")
    private val ORDER = listOf("shammvid", "shammkey", "shammthumb", "shammmeta")

    data class OutFile(
        val file: File?,
        val name: String,
        val protectedPkg: Boolean,
        val videoId: String?,
        val relativePath: String = name,
        val uri: String? = null,
        val size: Long = file?.length() ?: 0L,
    ) {
        fun length(): Long = when {
            file?.isFile == true -> file.length()
            size > 0L -> size
            else -> 0L
        }
    }

    /** Builds the send list. Only unencrypted video and audio are included. */
    fun buildList(ctx: Context, items: List<LocalVideo>): List<OutFile> {
        val out = ArrayList<OutFile>()
        for (v in items) {
            if (v.isEncrypted || v.isPdf) continue
            val f = v.filePath.takeIf { it.isNotBlank() }?.let { File(it) }
            val name = f?.name?.takeIf { it.isNotBlank() } ?: v.displayName.ifBlank { v.title }
            if (!TransferPack.isShareableName(name) || name.substringAfterLast('.', "").lowercase() in PROTECTED_EXTS) continue
            val rel = TransferPack.relativePath(v.folderName, name)
            when {
                f?.isFile == true -> out += OutFile(f, safeName(name), false, null, rel, v.contentUri, f.length())
                !v.contentUri.isNullOrBlank() -> out += OutFile(null, safeName(name), false, null, rel, v.contentUri, v.sizeBytes)
            }
        }
        return out
    }
}

interface ShareListener {
    fun onStatus(text: String)
    fun onProgress(done: Long, total: Long, file: String)
    fun onFinished(ok: Boolean, text: String)
}

/** Sender side. Accepts reconnects (resume) until the receiver says BYE or [stop] is called. */
class ShareServer(
    private val ctx: Context,
    private val all: List<ShareProto.OutFile>,
    private val code: String,
    private val myId: String,
    private val myName: String,
    private val listener: ShareListener,
) : Thread("xama-share-server") {
    @Volatile private var stopped = false
    private var server: ServerSocket? = null

    fun stopServer() { stopped = true; runCatching { server?.close() } }

    override fun run() {
        try {
            val ss = ServerSocket()
            ss.reuseAddress = true
            ss.bind(InetSocketAddress(ShareProto.PORT))
            server = ss
            while (!stopped) {
                val s = try { ss.accept() } catch (e: Exception) { if (stopped) break else continue }
                try {
                    if (serve(s)) { listener.onFinished(true, "Sent"); break }
                } catch (e: Exception) {
                    if (!stopped) listener.onStatus("Connection dropped – waiting for the other phone to resume…")
                } finally { runCatching { s.close() } }
            }
        } catch (e: Exception) {
            if (!stopped) listener.onFinished(false, "Couldn't start sharing: ${e.message}")
        } finally { runCatching { server?.close() } }
    }

    /** true when the receiver finished (BYE). */
    private fun serve(s: Socket): Boolean {
        s.soTimeout = 60_000
        s.tcpNoDelay = true
        val inp = BufferedInputStream(s.getInputStream())
        val out = s.getOutputStream().buffered(256 * 1024)
        val hello = ShareProto.readLine(inp)
        if (!hello.startsWith("HELLO ")) return false
        val h = JSONObject(hello.removePrefix("HELLO "))
        val peerId = h.optString("d").lowercase()
        val peerName = h.optString("n", "Phone")
        if (peerId.length != 64) { ShareProto.writeLine(out, "NO bad device"); return false }

        // Unencrypted files only. The QR pairing code authorizes this batch.
        val notes = ArrayList<String>()
        val files = all.filter { !it.protectedPkg && TransferPack.isShareableName(it.name) && it.length() > 0L }
        if (h.optString("c") != code) {
            ShareProto.writeLine(out, "NO wrong pairing code")
            listener.onFinished(false, "Not sent: wrong pairing code")
            return true
        }
        if (files.isEmpty()) {
            ShareProto.writeLine(out, "NO nothing to send")
            listener.onFinished(false, "Not sent: nothing to send")
            return true
        }
        val arr = JSONArray()
        files.forEach {
            arr.put(
                JSONObject().put("n", it.name).put("s", it.length()).put("g", "plain")
                    .put("p", it.relativePath)
            )
        }
        ShareProto.writeLine(out, "OK " + JSONObject().put("d", myId).put("n", myName).put("files", arr)
            .put("note", notes.joinToString("; ")).toString())
        listener.onStatus("Connected to $peerName")
        val total = files.sumOf { it.length() }
        val buf = ByteArray(128 * 1024)
        while (true) {
            val line = ShareProto.readLine(inp)
            if (line == "BYE") return true
            val parts = line.split(' ')
            if (parts.size != 3 || parts[0] != "GET") return false
            val idx = parts[1].toInt(); val off = parts[2].toLong()
            val f = files.getOrNull(idx) ?: return false
            val len = (f.length() - off).coerceAtLeast(0)
            ShareProto.writeLine(out, "DATA $len")
            val before = files.take(idx).sumOf { it.length() }
            val input = when {
                f.file?.isFile == true -> java.io.FileInputStream(f.file)
                !f.uri.isNullOrBlank() -> ctx.contentResolver.openInputStream(android.net.Uri.parse(f.uri))
                else -> null
            } ?: return false
            input.use { stream ->
                var skipped = 0L
                while (skipped < off) {
                    val n = stream.skip(off - skipped)
                    if (n <= 0L) break
                    skipped += n
                }
                var left = len
                var sent = off
                while (left > 0) {
                    val n = stream.read(buf, 0, minOf(buf.size.toLong(), left).toInt())
                    if (n < 0) break
                    out.write(buf, 0, n)
                    left -= n
                    sent += n
                    listener.onProgress(before + sent, total, f.name)
                }
            }
            out.flush()
        }
    }
}

/** Receiver side. Reconnects and resumes from *.part sizes after a drop. */
class ShareClient(
    private val ctx: Context,
    private val factory: SocketFactory,
    private val host: String,
    private val port: Int,
    private val code: String,
    private val myId: String,
    private val myName: String,
    private val listener: ShareListener,
) : Thread("xama-share-client") {
    @Volatile var stopped = false
    val received = ArrayList<File>()

    override fun run() {
        var attempts = 0
        while (!stopped && attempts < 40) {
            try {
                val r = session()
                if (r != null) { listener.onFinished(r.first, r.second); return }
            } catch (e: Exception) {
                attempts++
                if (stopped) return
                listener.onStatus("Connection dropped – resuming (${attempts})…")
                sleep(2000)
            }
        }
        if (!stopped) listener.onFinished(false, "Couldn't reach the other phone")
    }

    private fun destFor(name: String, relative: String, size: Long): File {
        val root = File(android.os.Environment.getExternalStoragePublicDirectory(android.os.Environment.DIRECTORY_DOWNLOADS), "XPlayer")
        val rel = relative.ifBlank { "XPlayer/${ShareProto.safeName(name)}" }
        val dest = File(TransferPack.destPath(root.absolutePath, rel))
        dest.parentFile?.mkdirs()
        if (!dest.exists() || (size > 0L && dest.length() == size)) return dest
        val taken = dest.parentFile?.list()?.map { File(dest.parentFile, it).absolutePath }?.toSet().orEmpty()
        return File(TransferPack.uniquePath(dest.absolutePath, taken))
    }

    /** null = retry, else (ok, message). */
    private fun session(): Pair<Boolean, String>? {
        val s = factory.createSocket()
        s.use { sock ->
            sock.connect(InetSocketAddress(host, port), 8000)
            sock.soTimeout = 60_000
            sock.tcpNoDelay = true
            val inp = BufferedInputStream(sock.getInputStream(), 256 * 1024)
            val out = sock.getOutputStream()
            ShareProto.writeLine(out, "HELLO " + JSONObject().put("d", myId).put("n", myName).put("c", code))
            val resp = ShareProto.readLine(inp)
            if (resp.startsWith("NO")) return false to ("Refused: " + resp.removePrefix("NO").trim())
            if (!resp.startsWith("OK ")) return null
            val o = JSONObject(resp.removePrefix("OK "))
            val senderName = o.optString("n", "Phone")
            val arr = o.getJSONArray("files")
            val files = (0 until arr.length()).map { arr.getJSONObject(it) }
            val total = files.sumOf { it.optLong("s") }
            var doneBefore = 0L
            val buf = ByteArray(128 * 1024)
            for ((i, f) in files.withIndex()) {
                val size = f.optLong("s"); val prot = f.optString("g") == "protected"
                val name = f.optString("n")
                if (prot || !TransferPack.isShareableName(name)) continue
                val target = destFor(name, f.optString("p"), size)
                if (size > 0L && target.isFile && target.length() == size) { doneBefore += size; continue }
                val work = File(ctx.getExternalFilesDir(null) ?: ctx.filesDir, "share_in").apply { mkdirs() }
                val part = File(work, target.name + ".part")
                if (part.length() > size) part.delete()
                val off = part.length()
                ShareProto.writeLine(out, "GET $i $off")
                val hdr = ShareProto.readLine(inp)
                if (!hdr.startsWith("DATA ")) return null
                var left = hdr.removePrefix("DATA ").trim().toLong()
                try {
                    java.io.FileOutputStream(part, true).use { fo ->
                        var got = off
                        while (left > 0) {
                            val n = try { inp.read(buf, 0, minOf(buf.size.toLong(), left).toInt()) } catch (e: SocketTimeoutException) { throw e }
                            if (n < 0) throw java.io.EOFException()
                            fo.write(buf, 0, n); left -= n; got += n
                            listener.onProgress(doneBefore + got, total, name)
                        }
                    }
                } catch (e: java.io.IOException) {
                    if (e is SocketTimeoutException || e is java.io.EOFException) throw e
                    return false to "Couldn't save received files. The phone may be out of storage."
                }
                if (part.length() != size) return null
                if (target.exists()) target.delete()
                val published = part.renameTo(target) ||
                    com.shammapps.xama.storage.PublicDownloads.writeFile(ctx, target, part)
                if (!published) {
                    part.copyTo(target, true)
                }
                part.delete()
                if (!target.isFile && !published) return false to "Couldn't save received files. Allow storage access and try again."
                received += target
                doneBefore += size
            }
            ShareProto.writeLine(out, "BYE")
            val note = o.optString("note")
            return true to ("Received ${files.size} file(s) from $senderName" + if (note.isNotBlank()) " · $note" else "")
        }
    }
}
