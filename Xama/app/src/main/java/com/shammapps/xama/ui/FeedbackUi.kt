package com.shammapps.xama.ui

import android.app.Activity
import android.graphics.Color
import android.view.Gravity
import android.view.View
import android.widget.EditText
import android.widget.ImageButton
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import com.shammapps.xama.R
import com.shammapps.xama.data.FeedbackStore
import com.shammapps.xama.data.LocalVideo

/** Simple offline rating + comments sheet used from the player and from Reels. */
object FeedbackUi {

    fun show(activity: Activity, video: LocalVideo, onChanged: (() -> Unit)? = null) {
        val pad = Ui.dp(activity, 16)
        val root = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(pad, pad, pad, pad)
        }
        val title = TextView(activity).apply {
            text = video.title
            textSize = 16f
            setTextColor(Color.WHITE)
        }
        val starsRow = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, Ui.dp(activity, 10), 0, Ui.dp(activity, 8))
        }
        val starButtons = ArrayList<ImageButton>()
        fun paintStars(rating: Int) {
            starButtons.forEachIndexed { i, b ->
                val on = i < rating
                b.setImageResource(if (on) R.drawable.ic_star else R.drawable.ic_star_outline)
                b.setColorFilter(if (on) 0xFFFFC107.toInt() else 0xFFFFFFFF.toInt())
            }
        }
        repeat(5) { idx ->
            val b = ImageButton(activity).apply {
                layoutParams = LinearLayout.LayoutParams(Ui.dp(activity, 44), Ui.dp(activity, 44))
                setBackgroundColor(Color.TRANSPARENT)
                setPadding(Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6))
                contentDescription = "${idx + 1} star"
                setOnClickListener {
                    FeedbackStore.rate(activity, video, idx + 1)
                    paintStars(idx + 1)
                    onChanged?.invoke()
                    Toast.makeText(activity, "Rated ${idx + 1} star${if (idx == 0) "" else "s"}", Toast.LENGTH_SHORT).show()
                }
            }
            starButtons.add(b)
            starsRow.addView(b)
        }
        val commentsBox = LinearLayout(activity).apply { orientation = LinearLayout.VERTICAL }
        fun reloadComments() {
            commentsBox.removeAllViews()
            val item = FeedbackStore.item(activity, video.id)
            paintStars(item?.rating ?: 0)
            val comments = item?.comments.orEmpty()
            if (comments.isEmpty()) {
                commentsBox.addView(TextView(activity).apply {
                    text = "No comments yet."
                    setTextColor(0x99FFFFFF.toInt())
                    textSize = 13f
                })
            } else {
                comments.asReversed().forEach { c ->
                    commentsBox.addView(TextView(activity).apply {
                        text = c.text
                        setTextColor(Color.WHITE)
                        textSize = 14f
                        setPadding(0, Ui.dp(activity, 6), 0, Ui.dp(activity, 6))
                    })
                }
            }
        }
        val scroll = ScrollView(activity).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                Ui.dp(activity, 180),
            )
            addView(commentsBox)
        }
        val input = EditText(activity).apply {
            hint = "Write a comment"
            setHintTextColor(0x88FFFFFF.toInt())
            setTextColor(Color.WHITE)
            maxLines = 4
        }
        val send = TextView(activity).apply {
            text = "Save comment"
            setTextColor(0xFFFFC107.toInt())
            textSize = 15f
            setPadding(0, Ui.dp(activity, 10), 0, 0)
            setOnClickListener {
                val text = input.text?.toString().orEmpty()
                if (text.isBlank()) {
                    Toast.makeText(activity, "Write a comment first", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                FeedbackStore.addComment(activity, video, text)
                input.setText("")
                reloadComments()
                onChanged?.invoke()
            }
        }
        root.addView(title)
        root.addView(TextView(activity).apply {
            text = "Tap a star to rate. Saved on this phone with the video."
            setTextColor(0x99FFFFFF.toInt())
            textSize = 12f
            setPadding(0, Ui.dp(activity, 4), 0, 0)
        })
        root.addView(starsRow)
        root.addView(scroll)
        root.addView(input)
        root.addView(send)
        reloadComments()

        AlertDialog.Builder(activity, com.google.android.material.R.style.ThemeOverlay_MaterialComponents_Dialog_Alert)
            .setTitle("Rate and comment")
            .setView(root)
            .setPositiveButton("Done", null)
            .show()
            .window?.setBackgroundDrawableResource(R.color.bg_dark)
        root.visibility = View.VISIBLE
    }
}
