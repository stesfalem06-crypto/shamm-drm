package com.shammapps.xama.ui

import android.app.Activity
import android.content.Intent
import android.widget.LinearLayout
import android.widget.TextView
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.sport.SportStore

/** Offline Sport hub drawn into the main Sport tab. */
object SportPanel {
    private val sections = listOf("Fixtures", "Highlights", "Reels", "News", "Stats", "Table", "Predictions")

    fun bind(
        activity: Activity,
        body: LinearLayout,
        section: String,
        league: String,
        onChange: (section: String, league: String) -> Unit,
    ) {
        body.removeAllViews()
        val pack = SportStore.load(activity)
        val leagues = com.shammapps.xama.sport.SportLeagues.present(pack)
        val selected = if (league == "All" || league in leagues) league else "All"
        body.addView(label(activity, if (pack.sample) "Sample offline pack" else "Offline sport pack", 13f, true))
        body.addView(chipBar(activity, listOf("All") + leagues, selected) { onChange(section, it) })
        body.addView(chipBar(activity, sections, section) { onChange(it, selected) })
        fun keep(itemLeague: String) = com.shammapps.xama.sport.SportLeagues.matches(itemLeague, selected, pack.league)
        when (section) {
            "Highlights" -> clips(
                activity, body,
                pack.highlights.filter { keep(it.league) }.map { it.title to SportStore.clipFile(SportStore.highlightDirs(activity), it.file) },
                reels = false,
            )
            "Reels" -> clips(
                activity, body,
                pack.reels.filter { keep(it.league) }.map { it.title to SportStore.clipFile(SportStore.reelDirs(activity), it.file) },
                reels = true,
            )
            "News" -> pack.news.filter { keep(it.league) }.forEach {
                body.addView(label(activity, "${it.league.ifBlank { pack.league }}\n${it.title}\n${it.body}", 15f, false))
            }
            "Stats" -> pack.stats.filter { keep(it.league) }.forEach {
                val rating = if (it.rating > 0.0) "  Rating ${it.rating}" else ""
                body.addView(label(activity, "${it.player} · ${it.team}\nGoals ${it.goals}  Assists ${it.assists}  Apps ${it.appearances}$rating", 15f, false))
            }
            "Table" -> {
                val rows = pack.table.filter { keep(it.league) }
                rows.groupBy { it.league.ifBlank { pack.league }.ifBlank { "League" } }.forEach { (name, group) ->
                    body.addView(label(activity, name, 14f, true))
                    body.addView(label(activity, "Pos  Team  P  W  D  L  GD  Pts", 13f, true))
                    group.forEach { body.addView(label(activity, "${it.pos}  ${it.team}  ${it.p}  ${it.w}  ${it.d}  ${it.l}  ${it.gd}  ${it.pts}", 14f, false)) }
                }
            }
            "Predictions" -> pack.predictions.filter { keep(it.league) }.forEach { fixture ->
                val saved = SportStore.pick(activity, fixture.id)
                body.addView(label(activity, "${fixture.home} vs ${fixture.away}  ${fixture.kickoff}\nYour pick stays on this phone: ${saved.ifBlank { "none" }}", 15f, false))
                val row = LinearLayout(activity)
                listOf(fixture.home, "Draw", fixture.away).forEach { choice ->
                    row.addView(TextView(activity).apply {
                        text = choice
                        setPadding(Ui.dp(activity, 10), Ui.dp(activity, 8), Ui.dp(activity, 10), Ui.dp(activity, 8))
                        setOnClickListener {
                            SportStore.savePick(activity, fixture.id, choice)
                            onChange("Predictions", selected)
                        }
                    })
                }
                body.addView(row)
            }
            else -> pack.fixtures.filter { keep(it.league) }.forEach {
                val score = it.score.ifBlank { it.status.ifBlank { "Upcoming" } }
                val tag = it.league.ifBlank { pack.league }
                body.addView(label(activity, "${it.home}  vs  ${it.away}\n${it.kickoff}  ·  $score" + if (tag.isBlank()) "" else "  ·  $tag", 15f, false))
            }
        }
        if (section == "Highlights" && pack.highlights.none { keep(it.league) }) {
            body.addView(label(activity, "No highlight videos synced yet. Copy them into the Sport Highlights folder.", 14f, false))
        }
        if (section == "Reels" && pack.reels.none { keep(it.league) }) {
            body.addView(label(activity, "No sport reels synced yet. Copy them into the Sport Reels folder.", 14f, false))
        }
    }

    private fun chipBar(activity: Activity, names: List<String>, selected: String, onPick: (String) -> Unit): android.widget.HorizontalScrollView {
        val chips = LinearLayout(activity).apply { orientation = LinearLayout.HORIZONTAL }
        names.forEach { name ->
            chips.addView(TextView(activity).apply {
                text = name
                setPadding(Ui.dp(activity, 12), Ui.dp(activity, 8), Ui.dp(activity, 12), Ui.dp(activity, 8))
                setOnClickListener { onPick(name) }
                alpha = if (name == selected) 1f else 0.55f
            })
        }
        return android.widget.HorizontalScrollView(activity).apply { addView(chips) }
    }

    private fun clips(activity: Activity, body: LinearLayout, items: List<Pair<String, java.io.File?>>, reels: Boolean) {
        items.forEach { (title, file) ->
            body.addView(label(activity, title.ifBlank { file?.name ?: "Missing video" }, 15f, false).apply {
                setOnClickListener {
                    if (file == null) return@setOnClickListener
                    val video = LocalVideo(
                        id = "sport-" + file.absolutePath.hashCode().toString(16),
                        title = title.ifBlank { file.nameWithoutExtension },
                        filePath = file.absolutePath,
                        isEncrypted = file.name.endsWith(".shammvid", true),
                        isVertical = reels,
                        folderName = if (reels) "Sport Reels" else "Sport Highlights",
                        sizeBytes = file.length(),
                        displayName = file.name,
                    )
                    com.shammapps.xama.data.LibraryCache.update(
                        com.shammapps.xama.data.LibraryCache.items.filter { it.id != video.id } + video
                    )
                    if (reels) {
                        activity.startActivity(Intent(activity, ReelsActivity::class.java).apply {
                            putStringArrayListExtra("video_ids", arrayListOf(video.id))
                        })
                    } else {
                        activity.startActivity(Intent(activity, PlayerActivity::class.java).apply {
                            putExtra(MainActivity.EXTRA_VIDEO_ID, video.id)
                            putExtra(MainActivity.EXTRA_TITLE, video.title)
                            putExtra(MainActivity.EXTRA_FILE_PATH, video.filePath)
                            putExtra(MainActivity.EXTRA_IS_ENCRYPTED, video.isEncrypted)
                            putStringArrayListExtra(PlayerActivity.EXTRA_PLAYLIST_IDS, arrayListOf(video.id))
                        })
                    }
                }
            })
        }
    }

    private fun label(activity: Activity, text: String, size: Float, bold: Boolean) = TextView(activity).apply {
        this.text = text
        textSize = size
        setPadding(0, Ui.dp(activity, 8), 0, Ui.dp(activity, 8))
        if (bold) setTypeface(typeface, android.graphics.Typeface.BOLD)
    }
}
