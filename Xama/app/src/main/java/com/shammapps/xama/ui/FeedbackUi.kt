package com.shammapps.xama.ui

import android.app.Activity
import android.view.Gravity
import android.view.LayoutInflater
import android.view.View
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.ImageButton
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.widget.NestedScrollView
import com.google.android.material.bottomsheet.BottomSheetBehavior
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.shammapps.xama.R
import com.shammapps.xama.data.FeedbackStore
import com.shammapps.xama.data.LocalVideo

/** TikTok-style comments sheet used from Reels and the regular player. */
object FeedbackUi {

    fun show(
        activity: Activity,
        video: LocalVideo,
        onChanged: (() -> Unit)? = null,
        onDismiss: (() -> Unit)? = null,
    ) {
        val dialog = BottomSheetDialog(activity)
        val root = LayoutInflater.from(activity).inflate(R.layout.sheet_feedback, null, false)
        val sheetHeight = (activity.resources.displayMetrics.heightPixels * 0.65f).toInt()
        root.layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            sheetHeight,
        )

        val countText = root.findViewById<TextView>(R.id.feedbackCount)
        val starsRow = root.findViewById<LinearLayout>(R.id.feedbackStars)
        val commentsBox = root.findViewById<LinearLayout>(R.id.feedbackComments)
        val scroll = root.findViewById<NestedScrollView>(R.id.feedbackScroll)
        val input = root.findViewById<EditText>(R.id.feedbackInput)
        val send = root.findViewById<TextView>(R.id.feedbackSend)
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
                layoutParams = LinearLayout.LayoutParams(Ui.dp(activity, 40), Ui.dp(activity, 40))
                setBackgroundColor(0x00000000)
                setPadding(Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6))
                contentDescription = "${idx + 1} star"
                setOnClickListener {
                    FeedbackStore.rate(activity, video, idx + 1)
                    paintStars(idx + 1)
                    onChanged?.invoke()
                }
            }
            starButtons.add(b)
            starsRow.addView(b)
        }

        fun reload() {
            commentsBox.removeAllViews()
            val item = FeedbackStore.item(activity, video.id)
            paintStars(item?.rating ?: 0)
            val comments = item?.comments.orEmpty()
            countText.text = if (comments.size == 1) "1 comment" else "${comments.size} comments"
            if (comments.isEmpty()) {
                commentsBox.addView(TextView(activity).apply {
                    text = "No comments yet. Be the first."
                    setTextColor(0x99FFFFFF.toInt())
                    textSize = 14f
                    gravity = Gravity.CENTER
                    setPadding(0, Ui.dp(activity, 28), 0, 0)
                })
            } else {
                comments.asReversed().forEach { c ->
                    commentsBox.addView(TextView(activity).apply {
                        text = c.text
                        setTextColor(0xFFF5F5F7.toInt())
                        textSize = 15f
                        setPadding(0, Ui.dp(activity, 10), 0, Ui.dp(activity, 10))
                    })
                }
            }
        }

        fun submit() {
            val text = input.text?.toString().orEmpty()
            if (text.isBlank()) {
                Toast.makeText(activity, "Write a comment first", Toast.LENGTH_SHORT).show()
                return
            }
            FeedbackStore.addComment(activity, video, text)
            input.setText("")
            reload()
            scroll.post { scroll.fullScroll(View.FOCUS_UP) }
            onChanged?.invoke()
        }

        send.setOnClickListener { submit() }
        input.setOnEditorActionListener { _, actionId, _ ->
            if (actionId == EditorInfo.IME_ACTION_SEND) {
                submit()
                true
            } else false
        }
        root.findViewById<View>(R.id.feedbackClose).setOnClickListener { dialog.dismiss() }
        reload()

        dialog.setContentView(root)
        dialog.setCanceledOnTouchOutside(true)
        dialog.setOnDismissListener { onDismiss?.invoke() }
        dialog.window?.setSoftInputMode(
            WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE or
                WindowManager.LayoutParams.SOFT_INPUT_STATE_HIDDEN
        )
        dialog.setOnShowListener {
            val sheet = dialog.findViewById<View>(com.google.android.material.R.id.design_bottom_sheet)
            sheet?.setBackgroundResource(R.drawable.bg_feedback_sheet)
            sheet?.layoutParams?.height = sheetHeight
            val behavior = dialog.behavior
            behavior.peekHeight = sheetHeight
            behavior.skipCollapsed = true
            behavior.isHideable = true
            behavior.state = BottomSheetBehavior.STATE_EXPANDED
            ViewCompat.setOnApplyWindowInsetsListener(root) { v, insets ->
                val ime = insets.getInsets(WindowInsetsCompat.Type.ime()).bottom
                val nav = insets.getInsets(WindowInsetsCompat.Type.navigationBars()).bottom
                v.setPadding(0, 0, 0, maxOf(ime, nav))
                insets
            }
            ViewCompat.requestApplyInsets(root)
        }
        dialog.show()
    }
}
