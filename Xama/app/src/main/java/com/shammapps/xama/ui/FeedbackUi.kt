package com.shammapps.xama.ui

import android.app.Activity
import android.graphics.Rect
import android.os.Build
import android.view.Gravity
import android.view.LayoutInflater
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowManager
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.ImageButton
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.widget.NestedScrollView
import com.google.android.material.bottomsheet.BottomSheetBehavior
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.shammapps.xama.R
import com.shammapps.xama.data.FeedbackFormat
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
        val screenH = activity.resources.displayMetrics.heightPixels
        val collapsedH = (screenH * 0.65f).toInt()
        root.layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            collapsedH,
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
                b.setColorFilter(
                    if (on) 0xFFFFC107.toInt()
                    else androidx.core.content.ContextCompat.getColor(activity, R.color.text_primary)
                )
            }
        }

        repeat(5) { idx ->
            val b = ImageButton(activity).apply {
                layoutParams = LinearLayout.LayoutParams(Ui.dp(activity, 40), Ui.dp(activity, 40))
                setBackgroundColor(0x00000000)
                setPadding(Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6), Ui.dp(activity, 6))
                contentDescription = "${idx + 1} star"
                setOnClickListener {
                    paintStars(idx + 1)
                    Thread {
                        runCatching { FeedbackStore.rate(activity, video, idx + 1) }
                        activity.runOnUiThread {
                            if (!activity.isFinishing && !activity.isDestroyed) onChanged?.invoke()
                        }
                    }.start()
                }
            }
            starButtons.add(b)
            starsRow.addView(b)
        }

        fun paintLoaded(item: FeedbackFormat.Item?) {
            if (activity.isFinishing || activity.isDestroyed) return
            commentsBox.removeAllViews()
            paintStars(item?.rating ?: 0)
            val comments = item?.comments.orEmpty()
            countText.text = if (comments.size == 1) "1 comment" else "${comments.size} comments"
            if (comments.isEmpty()) {
                commentsBox.addView(TextView(activity).apply {
                    text = "No comments yet. Be the first."
                    setTextColor(androidx.core.content.ContextCompat.getColor(activity, R.color.text_muted))
                    textSize = 14f
                    gravity = Gravity.CENTER
                    setPadding(0, Ui.dp(activity, 28), 0, 0)
                })
            } else {
                comments.asReversed().forEach { c ->
                    commentsBox.addView(TextView(activity).apply {
                        text = c.text
                        setTextColor(androidx.core.content.ContextCompat.getColor(activity, R.color.text_primary))
                        textSize = 15f
                        setPadding(0, Ui.dp(activity, 10), 0, Ui.dp(activity, 10))
                    })
                }
            }
        }

        fun reload() {
            commentsBox.removeAllViews()
            Thread {
                val item = runCatching { FeedbackStore.item(activity, video.id) }.getOrNull()
                activity.runOnUiThread { paintLoaded(item) }
            }.start()
        }

        fun submit() {
            val text = input.text?.toString().orEmpty()
            if (text.isBlank()) {
                Toast.makeText(activity, "Write a comment first", Toast.LENGTH_SHORT).show()
                return
            }
            input.setText("")
            Thread {
                runCatching { FeedbackStore.addComment(activity, video, text) }
                activity.runOnUiThread {
                    if (activity.isFinishing || activity.isDestroyed) return@runOnUiThread
                    reload()
                    scroll.post { scroll.fullScroll(View.FOCUS_UP) }
                    onChanged?.invoke()
                }
            }.start()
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
        if (video.isEncrypted) {
            com.shammapps.xama.security.SecurityGuard.protectWindow(dialog.window)
            com.shammapps.xama.security.SecurityGuard.enableScreenshotProtection(activity)
            dialog.setOnShowListener {
                com.shammapps.xama.security.SecurityGuard.protectWindow(dialog.window)
            }
        }
        dialog.setCanceledOnTouchOutside(true)
        dialog.window?.setSoftInputMode(
            WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE or
                WindowManager.LayoutParams.SOFT_INPUT_STATE_HIDDEN
        )
        if (Build.VERSION.SDK_INT >= 30) {
            dialog.window?.let { WindowCompat.setDecorFitsSystemWindows(it, false) }
        }

        var lastKeyboard = -1
        fun applyKeyboard(keyboard: Int, nav: Int) {
            val lift = keyboard.coerceAtLeast(0)
            if (lift == lastKeyboard && root.paddingBottom == maxOf(lift, nav)) return
            lastKeyboard = lift
            // Keep the input bar above the keyboard. When the keyboard is open,
            // grow the sheet into the space above it so the list stays scrollable.
            val targetH = if (lift > 0) {
                (screenH - lift).coerceIn(collapsedH / 2, collapsedH)
            } else collapsedH
            root.layoutParams = root.layoutParams.apply { height = targetH }
            root.setPadding(0, 0, 0, if (lift > 0) 0 else nav)
            val sheet = dialog.findViewById<View>(com.google.android.material.R.id.design_bottom_sheet)
            sheet?.layoutParams?.height = targetH
            // Lift the whole sheet so its bottom edge sits on top of the keyboard.
            sheet?.translationY = if (lift > 0) -lift.toFloat() else 0f
            dialog.behavior.peekHeight = targetH
            dialog.behavior.state = BottomSheetBehavior.STATE_EXPANDED
            root.requestLayout()
        }

        fun keyboardFromFrame(anchor: View): Int {
            val visible = Rect()
            anchor.getWindowVisibleDisplayFrame(visible)
            val full = anchor.rootView.height.takeIf { it > 0 } ?: screenH
            val covered = (full - visible.bottom).coerceAtLeast(0)
            return if (covered > screenH * 0.15f) covered else 0
        }

        val layoutListener = ViewTreeObserver.OnGlobalLayoutListener {
            val decor = dialog.window?.decorView ?: return@OnGlobalLayoutListener
            val insets = ViewCompat.getRootWindowInsets(decor)
            val ime = if (Build.VERSION.SDK_INT >= 30) {
                insets?.getInsets(WindowInsetsCompat.Type.ime())?.bottom ?: 0
            } else 0
            val nav = insets?.getInsets(WindowInsetsCompat.Type.navigationBars())?.bottom
                ?: insets?.systemWindowInsetBottom ?: 0
            val frame = keyboardFromFrame(decor)
            applyKeyboard(maxOf(ime, frame), nav)
        }

        dialog.setOnDismissListener {
            val vto = dialog.window?.decorView?.viewTreeObserver
            if (vto?.isAlive == true) vto.removeOnGlobalLayoutListener(layoutListener)
            onDismiss?.invoke()
        }
        dialog.setOnShowListener {
            val sheet = dialog.findViewById<View>(com.google.android.material.R.id.design_bottom_sheet)
            sheet?.setBackgroundResource(R.drawable.bg_feedback_sheet)
            sheet?.layoutParams?.height = collapsedH
            val behavior = dialog.behavior
            behavior.peekHeight = collapsedH
            behavior.skipCollapsed = true
            behavior.isHideable = true
            behavior.state = BottomSheetBehavior.STATE_EXPANDED
            val decor = dialog.window?.decorView ?: root
            ViewCompat.setOnApplyWindowInsetsListener(decor) { _, insets ->
                val ime = if (Build.VERSION.SDK_INT >= 30) insets.getInsets(WindowInsetsCompat.Type.ime()).bottom else 0
                val nav = insets.getInsets(WindowInsetsCompat.Type.navigationBars()).bottom
                applyKeyboard(maxOf(ime, keyboardFromFrame(decor)), nav)
                insets
            }
            decor.viewTreeObserver.addOnGlobalLayoutListener(layoutListener)
            ViewCompat.requestApplyInsets(decor)
            applyKeyboard(0, 0)
        }
        dialog.show()
    }
}
