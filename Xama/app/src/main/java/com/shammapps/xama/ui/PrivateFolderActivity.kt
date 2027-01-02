package com.shammapps.xama.ui

import android.content.Intent
import android.os.Bundle
import android.text.InputType
import android.view.View
import android.view.WindowManager
import android.widget.EditText
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.shammapps.xama.R
import com.shammapps.xama.data.LibraryCache
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.privatefolder.PrivatePlayback
import com.shammapps.xama.privatefolder.PrivatePin
import com.shammapps.xama.privatefolder.PrivateStore
import com.shammapps.xama.security.SecurityGuard

/** PIN-locked private folder. Locks again when the user leaves or backgrounds the app. */
class PrivateFolderActivity : AppCompatActivity() {
    private var unlocked = false
    private var pendingHide: LocalVideo? = null
    private val deleteLauncher = registerForActivityResult(
        androidx.activity.result.contract.ActivityResultContracts.StartIntentSenderForResult()
    ) { result ->
        val video = pendingHide
        pendingHide = null
        if (video == null || result.resultCode != RESULT_OK) {
            toast("Could not move that file")
            return@registerForActivityResult
        }
        Thread {
            val ok = PrivateStore.hide(this, video)
            runOnUiThread {
                toast(if (ok) "Moved to Private Folder" else "Could not move that file")
                PrivateStore.libraryDirty = true
                if (unlocked) showList()
            }
        }.start()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        SecurityGuard.enableScreenshotProtection(this)
        window.setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE)
        setContentView(R.layout.activity_private_folder)
        findViewById<View>(R.id.privateBack).setOnClickListener { finish() }
        findViewById<View>(R.id.privateAdd).setOnClickListener { pickFromLibrary() }
        findViewById<View>(R.id.privateSettings).setOnClickListener { changePin() }
        if (!PrivateStore.isConfigured(this)) showSetup() else showUnlock()
    }

    override fun onPause() {
        super.onPause()
        unlocked = false
        com.shammapps.xama.privatefolder.PrivateSession.unlocked = false
    }

    override fun onResume() {
        super.onResume()
        if (!unlocked) {
            if (!PrivateStore.isConfigured(this)) showSetup() else showUnlock()
        }
    }

    private fun showSetup() {
        unlocked = false
        showGate("Create a 4-digit PIN", "Enter the PIN twice, then a recovery question.")
        findViewById<View>(R.id.privateUnlock).setOnClickListener {
            val pin = pinText()
            if (!PrivatePin.isFourDigitPin(pin)) {
                toast("PIN must be 4 digits")
                return@setOnClickListener
            }
            prompt("Confirm PIN", true) { confirm ->
                if (confirm != pin) {
                    toast("PINs do not match")
                    return@prompt
                }
                prompt("Security question", false) { question ->
                    if (question.isBlank()) {
                        toast("Enter a question")
                        return@prompt
                    }
                    prompt("Answer", false) { answer ->
                        if (answer.isBlank()) {
                            toast("Enter an answer")
                            return@prompt
                        }
                        PrivateStore.setup(this, pin, question, answer)
                        unlocked = true
                        com.shammapps.xama.privatefolder.PrivateSession.unlocked = true
                        showList()
                    }
                }
            }
        }
        findViewById<View>(R.id.privateForgot).visibility = View.GONE
    }

    private fun showUnlock() {
        unlocked = false
        showGate("Private Folder", "Enter your 4-digit PIN")
        findViewById<View>(R.id.privateUnlock).setOnClickListener {
            if (PrivateStore.checkPin(this, pinText())) {
                unlocked = true
                com.shammapps.xama.privatefolder.PrivateSession.unlocked = true
                showList()
            } else toast("Wrong PIN")
        }
        findViewById<View>(R.id.privateForgot).visibility = View.VISIBLE
        findViewById<View>(R.id.privateForgot).setOnClickListener { recover() }
    }

    private fun recover() {
        val q = PrivateStore.question(this).ifBlank { "Security question" }
        prompt(q, false) { answer ->
            if (!PrivateStore.checkAnswer(this, answer)) {
                toast("Wrong answer")
                return@prompt
            }
            prompt("New 4-digit PIN", true) { pin ->
                if (!PrivatePin.isFourDigitPin(pin)) {
                    toast("PIN must be 4 digits")
                    return@prompt
                }
                PrivateStore.changePin(this, pin)
                unlocked = true
                com.shammapps.xama.privatefolder.PrivateSession.unlocked = true
                showList()
            }
        }
    }

    private fun changePin() {
        if (!unlocked) return
        prompt("Current PIN", true) { current ->
            if (!PrivateStore.checkPin(this, current)) {
                toast("Wrong PIN")
                return@prompt
            }
            prompt("New 4-digit PIN", true) { pin ->
                if (!PrivatePin.isFourDigitPin(pin)) {
                    toast("PIN must be 4 digits")
                    return@prompt
                }
                PrivateStore.changePin(this, pin)
                toast("PIN changed")
            }
        }
    }

    private fun showList() {
        findViewById<View>(R.id.privateGate).visibility = View.GONE
        findViewById<View>(R.id.privateBody).visibility = View.VISIBLE
        val items = PrivateStore.asVideos(this)
        PrivatePlayback.items = items
        val list = findViewById<RecyclerView>(R.id.privateList)
        list.layoutManager = LinearLayoutManager(this)
        list.adapter = PrivateAdapter(items, ::openItem, ::restoreItem)
        findViewById<TextView>(R.id.privateEmpty).visibility = if (items.isEmpty()) View.VISIBLE else View.GONE
    }

    private fun pickFromLibrary() {
        if (!unlocked) return
        val choices = LibraryCache.items.filter { !it.isPdf }
        if (choices.isEmpty()) {
            toast("No videos or music to add")
            return
        }
        val labels = choices.map { it.title }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("Add to Private Folder")
            .setItems(labels) { _, which ->
                Thread {
                    val ok = PrivateStore.hide(this, choices[which])
                    runOnUiThread {
                        if (!ok) {
                            val consent = PrivateStore.deleteConsent(this, choices[which])
                            if (consent != null) {
                                pendingHide = choices[which]
                                deleteLauncher.launch(androidx.activity.result.IntentSenderRequest.Builder(consent).build())
                                return@runOnUiThread
                            }
                        }
                        toast(if (ok) "Moved to Private Folder" else "Could not move that file")
                        PrivateStore.libraryDirty = true
                        if (unlocked) showList()
                    }
                }.start()
            }
            .show()
    }

    private fun restoreItem(video: LocalVideo) {
        Thread {
            val ok = PrivateStore.restore(this, video.id)
            runOnUiThread {
                toast(if (ok) "Restored" else "Could not restore")
                PrivateStore.libraryDirty = true
                if (unlocked) showList()
            }
        }.start()
    }

    private fun openItem(video: LocalVideo) {
        PrivatePlayback.items = PrivateStore.asVideos(this)
        if (video.isAudio) {
            AudioPlayerActivity.start(this, PrivatePlayback.items.filter { it.isAudio }, 
                PrivatePlayback.items.filter { it.isAudio }.indexOfFirst { it.id == video.id }.coerceAtLeast(0), false)
            return
        }
        if (video.isVertical) {
            val feed = PrivatePlayback.items.filter { it.isVertical && !it.isAudio }
            startActivity(Intent(this, ReelsActivity::class.java).apply {
                putExtra(MainActivity.EXTRA_START_INDEX, feed.indexOfFirst { it.id == video.id }.coerceAtLeast(0))
                putStringArrayListExtra("video_ids", ArrayList(feed.map { it.id }))
                putExtra(EXTRA_PRIVATE, true)
            })
            return
        }
        startActivity(Intent(this, PlayerActivity::class.java).apply {
            putExtra(MainActivity.EXTRA_VIDEO_ID, video.id)
            putExtra(MainActivity.EXTRA_TITLE, video.title)
            putExtra(MainActivity.EXTRA_FILE_PATH, video.filePath)
            putExtra(MainActivity.EXTRA_IS_ENCRYPTED, video.isEncrypted)
            putExtra(MainActivity.EXTRA_IV_BASE64, video.ivBase64)
            putExtra(EXTRA_PRIVATE, true)
            putStringArrayListExtra(PlayerActivity.EXTRA_PLAYLIST_IDS, ArrayList(PrivatePlayback.items.filter { !it.isAudio }.map { it.id }))
        })
    }

    private fun showGate(title: String, subtitle: String) {
        findViewById<View>(R.id.privateGate).visibility = View.VISIBLE
        findViewById<View>(R.id.privateBody).visibility = View.GONE
        findViewById<TextView>(R.id.privateGateTitle).text = title
        findViewById<TextView>(R.id.privateGateSub).text = subtitle
        findViewById<EditText>(R.id.privatePin).setText("")
    }

    private fun pinText() = findViewById<EditText>(R.id.privatePin).text?.toString().orEmpty()

    private fun prompt(title: String, numeric: Boolean, onOk: (String) -> Unit) {
        val input = EditText(this).apply {
            inputType = if (numeric) InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_VARIATION_PASSWORD
            else InputType.TYPE_CLASS_TEXT
        }
        AlertDialog.Builder(this).setTitle(title).setView(input)
            .setPositiveButton("OK") { _, _ -> onOk(input.text?.toString().orEmpty()) }
            .setNegativeButton("Cancel", null)
            .show()
            .also { SecurityGuard.protectWindow(it.window) }
    }

    private fun toast(msg: String) = Toast.makeText(this, msg, Toast.LENGTH_SHORT).show()

    companion object {
        const val EXTRA_PRIVATE = "private_playback"
    }
}

private class PrivateAdapter(
    private val items: List<LocalVideo>,
    private val onOpen: (LocalVideo) -> Unit,
    private val onRestore: (LocalVideo) -> Unit,
) : RecyclerView.Adapter<PrivateAdapter.H>() {
    class H(v: View) : RecyclerView.ViewHolder(v) {
        val title: TextView = v.findViewById(android.R.id.text1)
    }

    override fun onCreateViewHolder(parent: android.view.ViewGroup, viewType: Int): H {
        val tv = TextView(parent.context).apply {
            id = android.R.id.text1
            setPadding(32, 28, 32, 28)
            setTextColor(androidx.core.content.ContextCompat.getColor(parent.context, R.color.text_primary))
            textSize = 16f
        }
        return H(tv)
    }

    override fun onBindViewHolder(holder: H, position: Int) {
        val item = items[position]
        holder.title.text = item.title + if (item.isAudio) "  ·  audio" else ""
        holder.itemView.setOnClickListener { onOpen(item) }
        holder.itemView.setOnLongClickListener {
            onRestore(item)
            true
        }
    }

    override fun getItemCount() = items.size
}
