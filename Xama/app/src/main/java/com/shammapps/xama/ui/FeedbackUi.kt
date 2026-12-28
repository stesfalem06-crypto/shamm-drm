package com.shammapps.xama.ui

import android.app.Activity
import android.widget.ImageButton
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import com.shammapps.xama.data.FeedbackStore
import com.shammapps.xama.data.LocalVideo

/** 1–5 star rating. Existing comments in xama-feedback.json are left untouched. */
object FeedbackUi {
    fun show(
        activity: Activity,
        video: LocalVideo,
        onChanged: (() -> Unit)? = null,
        onDismiss: (() -> Unit)? = null,
    ) {
        val row = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(Ui.dp(activity, 16), Ui.dp(activity, 12), Ui.dp(activity, 16), Ui.dp(activity, 8))
        }
        val stars = ArrayList<ImageButton>()
        fun paint(rating: Int) {
            stars.forEachIndexed { i, button ->
                val on = i < rating
                button.setImageResource(if (on) com.shammapps.xama.R.drawable.ic_star else com.shammapps.xama.R.drawable.ic_star_outline)
                button.setColorFilter(if (on) 0xFFFFC107.toInt() else 0xFF8A8F98.toInt())
            }
        }
        val current = FeedbackStore.item(activity, video.id)?.rating ?: 0
        repeat(5) { idx ->
            val button = ImageButton(activity).apply {
                layoutParams = LinearLayout.LayoutParams(Ui.dp(activity, 48), Ui.dp(activity, 48))
                setBackgroundColor(0x00000000)
                contentDescription = "${idx + 1} star"
                setOnClickListener {
                    paint(idx + 1)
                    Thread {
                        runCatching { FeedbackStore.rate(activity, video, idx + 1) }
                        activity.runOnUiThread { onChanged?.invoke() }
                    }.start()
                }
            }
            stars.add(button)
            row.addView(button)
        }
        paint(current)
        val title = TextView(activity).apply {
            text = video.title
            setPadding(Ui.dp(activity, 20), Ui.dp(activity, 16), Ui.dp(activity, 20), 0)
            textSize = 16f
        }
        val box = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            addView(title)
            addView(row)
        }
        val dialog = AlertDialog.Builder(activity)
            .setTitle("Rate")
            .setView(box)
            .setPositiveButton("Done", null)
            .setOnDismissListener { onDismiss?.invoke() }
            .show()
        if (video.isEncrypted) {
            com.shammapps.xama.security.SecurityGuard.protectWindow(dialog.window)
        }
    }
}
