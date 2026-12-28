package com.shammapps.xama.ui

import android.app.Activity
import android.content.Intent
import android.graphics.BitmapFactory
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.core.content.ContextCompat
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.shammapps.xama.R
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.sport.SportBadges
import com.shammapps.xama.sport.SportFixture
import com.shammapps.xama.sport.SportLeagues
import com.shammapps.xama.sport.SportNews
import com.shammapps.xama.sport.SportStore
import com.shammapps.xama.util.ThumbLoader

/** Broadcast-style offline Sport hub. */
object SportPanel {
    private val sections = listOf("Fixtures", "Highlights", "Reels", "News", "Stats", "Table", "Predictions")
    var query: String = ""

    fun bind(
        activity: Activity,
        body: LinearLayout,
        section: String,
        league: String,
        onChange: (section: String, league: String) -> Unit,
    ) {
        body.removeAllViews()
        val pack = SportStore.load(activity)
        val leagues = SportLeagues.present(pack)
        val selected = if (league == "All" || league in leagues) league else "All"
        body.setBackgroundColor(color(activity, R.color.sport_bg))
        (body.parent as? View)?.setBackgroundColor(color(activity, R.color.sport_bg))

        body.addView(text(activity, if (pack.sample) "Sample offline pack" else "Offline sport pack", 12f, false, R.color.sport_muted))
        body.addView(searchBox(activity, section, selected, onChange))
        body.addView(leagueBar(activity, listOf("All") + leagues, selected) { onChange(section, it) })
        body.addView(sectionBar(activity, section) { onChange(it, selected) })

        fun keepLeague(itemLeague: String) = SportLeagues.matches(itemLeague, selected, pack.league)
        fun hit(vararg parts: String) = query.isBlank() || parts.any { it.contains(query, ignoreCase = true) }

        when (section) {
            "Highlights" -> media(activity, body, mergeClips(
                pack.highlights.filter { keepLeague(it.league) && hit(it.title, it.league) }.map {
                    Triple(it.title, SportStore.clipFile(SportStore.highlightDirs(activity), it.file), it.league)
                },
                detected(activity, com.shammapps.xama.sport.SportVideoScan.HIGHLIGHTS, selected) { hit(*it) },
            ), reels = false)
            "Reels" -> media(activity, body, mergeClips(
                pack.reels.filter { keepLeague(it.league) && hit(it.title, it.league) }.map {
                    Triple(it.title, SportStore.clipFile(SportStore.reelDirs(activity), it.file), it.league)
                },
                detected(activity, com.shammapps.xama.sport.SportVideoScan.REELS, selected) { hit(*it) },
            ), reels = true)
            "News" -> {
                val newsVideos = detected(activity, com.shammapps.xama.sport.SportVideoScan.NEWS, selected) { hit(*it) }
                if (newsVideos.isNotEmpty()) media(activity, body, newsVideos, reels = false)
                pack.news.filter { keepLeague(it.league) && hit(it.title, it.body, it.league) }.forEach {
                    body.addView(newsCard(activity, it, pack.league))
                }
                if (newsVideos.isEmpty() && pack.news.none { keepLeague(it.league) && hit(it.title, it.body, it.league) }) {
                    body.addView(emptyCard(activity, "No news yet", "Sport news videos and articles will appear here."))
                }
            }
            "Stats" -> {
                val rows = pack.stats.filter { keepLeague(it.league) && hit(it.player, it.team, it.league) }.sortedByDescending { it.goals }
                val leader = rows.maxOfOrNull { it.goals }?.coerceAtLeast(1) ?: 1
                rows.forEachIndexed { index, stat -> body.addView(statCard(activity, index + 1, stat, leader)) }
            }
            "Table" -> pack.table.filter { keepLeague(it.league) && hit(it.team, it.league) }
                .groupBy { it.league.ifBlank { pack.league }.ifBlank { "League" } }
                .forEach { (name, group) -> body.addView(tableCard(activity, name, group)) }
            "Predictions" -> {
                val picks = pack.predictions.filter { keepLeague(it.league) && hit(it.home, it.away, it.league) }
                val saved = picks.count { SportStore.pick(activity, it.id).isNotBlank() }
                body.addView(pill(activity, "$saved / ${picks.size} Picks Saved", active = true))
                picks.forEach { body.addView(predictionCard(activity, it, selected, onChange)) }
            }
            else -> fixtures(activity, body, pack.fixtures.filter { keepLeague(it.league) && hit(it.home, it.away, it.league, it.status) }, pack.league, selected, onChange)
        }
    }

    private fun fixtures(
        activity: Activity,
        body: LinearLayout,
        items: List<SportFixture>,
        packLeague: String,
        league: String,
        onChange: (String, String) -> Unit,
    ) {
        if (items.isEmpty()) {
            body.addView(emptyCard(activity, "No matches", "No fixtures match this league or search."))
            return
        }
        val featured = items.filter { it.score.isBlank() }.ifEmpty { items }.take(6)
        body.addView(text(activity, "Featured", 16f, true, R.color.sport_text))
        val rail = LinearLayout(activity).apply { orientation = LinearLayout.HORIZONTAL }
        featured.forEach { rail.addView(heroCard(activity, it, packLeague, league, onChange)) }
        body.addView(HorizontalScrollView(activity).apply {
            isHorizontalScrollBarEnabled = false
            addView(rail)
        })
        body.addView(text(activity, "Match Schedule", 16f, true, R.color.sport_text))
        items.forEach { body.addView(matchRow(activity, it, packLeague, league, onChange)) }
    }

    private fun heroCard(activity: Activity, match: SportFixture, packLeague: String, league: String, onChange: (String, String) -> Unit): View {
        val card = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 16), dp(activity, 14), dp(activity, 16), dp(activity, 14))
            background = round(activity, R.color.sport_hero, 20)
            layoutParams = LinearLayout.LayoutParams(dp(activity, 280), LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginEnd = dp(activity, 10)
            }
            setOnClickListener { showMatch(activity, match, packLeague, league, onChange) }
        }
        card.addView(text(activity, match.league.ifBlank { packLeague }, 12f, true, R.color.sport_hero_text))
        val row = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(activity, 10), 0, dp(activity, 8))
        }
        row.addView(crestCol(activity, match.home, true))
        row.addView(text(activity, match.score.ifBlank { "VS" }, 26f, true, R.color.sport_hero_text).apply {
            gravity = Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(crestCol(activity, match.away, true))
        card.addView(row)
        card.addView(text(activity, match.status.ifBlank { match.kickoff }, 12f, true, R.color.sport_hero_text))
        return card
    }

    private fun matchRow(activity: Activity, match: SportFixture, packLeague: String, league: String, onChange: (String, String) -> Unit): View {
        val card = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(activity, 12), dp(activity, 10), dp(activity, 12), dp(activity, 10))
            background = cardBg(activity)
            layoutParams = marginBottom(activity)
            setOnClickListener { showMatch(activity, match, packLeague, league, onChange) }
        }
        card.addView(crest(activity, match.home, 34))
        card.addView(text(activity, match.home, 13f, true, R.color.sport_text).apply {
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(activity, 8), 0, dp(activity, 6), 0)
        })
        val center = match.score.ifBlank { match.kickoff.ifBlank { "VS" } }
        card.addView(pill(activity, center, active = match.score.isNotBlank()))
        card.addView(text(activity, match.away, 13f, true, R.color.sport_text).apply {
            gravity = Gravity.END
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(activity, 6), 0, dp(activity, 8), 0)
        })
        card.addView(crest(activity, match.away, 34))
        return card
    }

    private fun showMatch(activity: Activity, match: SportFixture, packLeague: String, league: String, onChange: (String, String) -> Unit) {
        val dialog = BottomSheetDialog(activity)
        val box = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 20), dp(activity, 18), dp(activity, 20), dp(activity, 24))
            setBackgroundColor(color(activity, R.color.sport_bg))
        }
        box.addView(text(activity, match.league.ifBlank { packLeague }, 13f, true, R.color.sport_muted))
        val row = LinearLayout(activity).apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(activity, 12), 0, dp(activity, 12)) }
        row.addView(crestCol(activity, match.home, false))
        row.addView(text(activity, match.score.ifBlank { "VS" }, 28f, true, R.color.sport_text).apply {
            gravity = Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(crestCol(activity, match.away, false))
        box.addView(row)
        box.addView(text(activity, listOf(match.kickoff, match.status).filter { it.isNotBlank() }.joinToString(" · "), 14f, false, R.color.sport_muted))
        if (match.score.isBlank()) {
            box.addView(pill(activity, "Predict", active = true).apply {
                setOnClickListener {
                    dialog.dismiss()
                    onChange("Predictions", league)
                }
            })
        }
        dialog.setContentView(box)
        dialog.show()
    }

    private fun tableCard(activity: Activity, league: String, rows: List<com.shammapps.xama.sport.SportRow>): View {
        val card = cardColumn(activity)
        card.addView(text(activity, league, 16f, true, R.color.sport_text))
        card.addView(text(activity, "#   Club                         P  W  D  L  GD  Pts", 11f, true, R.color.sport_muted))
        val size = rows.size
        rows.sortedBy { it.pos }.forEach { row ->
            val line = LinearLayout(activity).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(0, dp(activity, 6), 0, dp(activity, 6))
            }
            val bar = View(activity).apply {
                layoutParams = LinearLayout.LayoutParams(dp(activity, 4), dp(activity, 22)).apply { marginEnd = dp(activity, 6) }
                setBackgroundColor(zoneColor(row.pos, size))
            }
            line.addView(bar)
            line.addView(text(activity, row.pos.toString(), 13f, true, R.color.sport_text).apply { width = dp(activity, 22) })
            line.addView(crest(activity, row.team, 22))
            line.addView(text(activity, row.team, 13f, false, R.color.sport_text).apply {
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                setPadding(dp(activity, 6), 0, 0, 0)
                maxLines = 1
            })
            line.addView(text(activity, "${row.p}  ${row.w}  ${row.d}  ${row.l}  ${row.gd}", 12f, false, R.color.sport_muted))
            line.addView(text(activity, row.pts.toString(), 14f, true, R.color.sport_text).apply { setPadding(dp(activity, 8), 0, 0, 0) })
            card.addView(line)
        }
        card.addView(text(activity, "Lime: Champions League   Amber: Europa   Red: relegation", 11f, false, R.color.sport_muted))
        return card
    }

    private fun statCard(activity: Activity, rank: Int, stat: com.shammapps.xama.sport.SportStat, leader: Int): View {
        val card = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(activity, 12), dp(activity, 12), dp(activity, 12), dp(activity, 12))
            background = cardBg(activity)
            layoutParams = marginBottom(activity)
        }
        card.addView(text(activity, "#$rank", 16f, true, if (rank <= 3) R.color.sport_accent else R.color.sport_muted).apply {
            width = dp(activity, 36)
        })
        val avatar = ImageView(activity).apply {
            layoutParams = LinearLayout.LayoutParams(dp(activity, 46), dp(activity, 46))
            setImageBitmap(SportBadges.crest(activity, stat.team.ifBlank { stat.player }, 46))
        }
        card.addView(avatar)
        val info = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(activity, 10), 0, dp(activity, 8), 0)
        }
        info.addView(text(activity, stat.player, 15f, true, R.color.sport_text))
        info.addView(text(activity, stat.team, 12f, false, R.color.sport_muted))
        val chips = LinearLayout(activity)
        chips.addView(pill(activity, "A ${stat.assists}", false))
        chips.addView(pill(activity, "Apps ${stat.appearances}", false))
        if (stat.rating > 0.0) chips.addView(pill(activity, "Rating ${stat.rating}", false))
        info.addView(chips)
        val track = FrameLayout(activity).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(activity, 6)).apply { topMargin = dp(activity, 6) }
            background = round(activity, R.color.sport_card_alt, 4)
        }
        val fill = View(activity).apply {
            background = round(activity, R.color.sport_lime, 4)
            layoutParams = FrameLayout.LayoutParams(dp(activity, (120 * stat.goals / leader).coerceAtLeast(8)), dp(activity, 6))
        }
        track.addView(fill)
        info.addView(track)
        card.addView(info)
        card.addView(text(activity, stat.goals.toString(), 26f, true, R.color.sport_text))
        return card
    }

    private fun newsCard(activity: Activity, news: SportNews, packLeague: String): View {
        val card = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(dp(activity, 10), dp(activity, 10), dp(activity, 10), dp(activity, 10))
            background = cardBg(activity)
            layoutParams = marginBottom(activity)
            setOnClickListener { showArticle(activity, news, packLeague) }
        }
        val art = ImageView(activity).apply {
            layoutParams = LinearLayout.LayoutParams(dp(activity, 84), dp(activity, 84))
            scaleType = ImageView.ScaleType.CENTER_CROP
            background = round(activity, R.color.sport_hero, 14)
            setImageBitmap(SportBadges.leagueMark(activity, news.league.ifBlank { packLeague }, 42))
        }
        val local = SportStore.imageFile(activity, news.image)
        if (local != null) {
            Thread {
                val bmp = BitmapFactory.decodeFile(local.absolutePath)
                activity.runOnUiThread { if (bmp != null) art.setImageBitmap(bmp) }
            }.start()
        }
        card.addView(art)
        val info = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 10), 0, 0, 0)
        }
        info.addView(text(activity, "${news.league.ifBlank { packLeague }.uppercase()}  ·  ${news.date}", 11f, true, R.color.sport_accent))
        info.addView(text(activity, news.title, 15f, true, R.color.sport_text).apply { maxLines = 2 })
        info.addView(text(activity, news.body, 13f, false, R.color.sport_muted).apply { maxLines = 2 })
        info.addView(text(activity, "READ MORE ›", 12f, true, R.color.sport_accent))
        card.addView(info)
        return card
    }

    private fun showArticle(activity: Activity, news: SportNews, packLeague: String) {
        val dialog = BottomSheetDialog(activity)
        val box = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 20), dp(activity, 18), dp(activity, 20), dp(activity, 28))
            setBackgroundColor(color(activity, R.color.sport_bg))
        }
        box.addView(text(activity, "${news.league.ifBlank { packLeague }}  ·  ${news.date}", 12f, true, R.color.sport_accent))
        box.addView(text(activity, news.title, 20f, true, R.color.sport_text))
        box.addView(text(activity, news.body, 15f, false, R.color.sport_text))
        dialog.setContentView(box)
        dialog.show()
    }

    private fun predictionCard(activity: Activity, match: SportFixture, league: String, onChange: (String, String) -> Unit): View {
        val card = cardColumn(activity)
        card.addView(text(activity, "${match.league}  ·  ${match.kickoff}", 12f, true, R.color.sport_muted))
        val row = LinearLayout(activity).apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(activity, 8), 0, dp(activity, 8)) }
        row.addView(crestCol(activity, match.home, false))
        row.addView(text(activity, "VS", 16f, true, R.color.sport_text).apply {
            gravity = Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(crestCol(activity, match.away, false))
        card.addView(row)
        val saved = SportStore.pick(activity, match.id)
        val picks = LinearLayout(activity)
        listOf("1" to match.home, "X" to "Draw", "2" to match.away).forEach { (label, value) ->
            picks.addView(pill(activity, label, saved == value).apply {
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(activity, 6) }
                gravity = Gravity.CENTER
                setOnClickListener {
                    SportStore.savePick(activity, match.id, value)
                    onChange("Predictions", league)
                }
            })
        }
        card.addView(picks)
        return card
    }

    private fun detected(
        activity: Activity,
        kind: String,
        league: String,
        hit: (Array<out String>) -> Boolean,
    ): List<Triple<String, java.io.File?, String>> {
        return com.shammapps.xama.sport.SportVideoScan.scan(activity, com.shammapps.xama.data.LibraryCache.items)
            .filter { it.kind == kind }
            .filter { league == "All" || it.league.isBlank() || it.league.equals(league, true) }
            .filter { hit(arrayOf(it.title, it.league, it.path)) }
            .map { Triple(it.title, it.path.takeIf { path -> path.isNotBlank() }?.let { path -> java.io.File(path) }, it.league) }
    }

    private fun mergeClips(
        packed: List<Triple<String, java.io.File?, String>>,
        found: List<Triple<String, java.io.File?, String>>,
    ): List<Triple<String, java.io.File?, String>> {
        val seen = HashSet<String>()
        val out = ArrayList<Triple<String, java.io.File?, String>>()
        for (item in packed + found) {
            val key = item.second?.absolutePath?.lowercase() ?: item.first.lowercase()
            if (seen.add(key)) out += item
        }
        return out
    }

    private fun media(activity: Activity, body: LinearLayout, items: List<Triple<String, java.io.File?, String>>, reels: Boolean) {
        if (items.isEmpty()) {
            body.addView(emptyCard(activity, if (reels) "No reels synced yet" else "No highlights synced yet", "Use X Seller to sync Sport videos onto this phone. They will play here offline."))
            return
        }
        items.forEach { (title, file, league) ->
            val card = cardColumn(activity)
            val frame = FrameLayout(activity).apply {
                layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(activity, if (reels) 220 else 168))
                background = round(activity, R.color.sport_card_alt, 16)
            }
            val image = ImageView(activity).apply {
                layoutParams = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
                scaleType = ImageView.ScaleType.CENTER_CROP
            }
            frame.addView(image)
            val play = ImageView(activity).apply {
                setImageResource(R.drawable.ic_sport_play)
                background = round(activity, R.color.sport_lime, 28)
                setPadding(dp(activity, 12), dp(activity, 12), dp(activity, 12), dp(activity, 12))
                layoutParams = FrameLayout.LayoutParams(dp(activity, 52), dp(activity, 52), Gravity.CENTER)
            }
            frame.addView(play)
            if (file != null) {
                ThumbLoader.load(
                    activity,
                    LocalVideo(id = file.absolutePath, title = title, filePath = file.absolutePath, isEncrypted = file.name.endsWith(".shammvid", true)),
                    image,
                    file.absolutePath,
                )
            }
            card.addView(frame)
            card.addView(text(activity, league, 11f, true, R.color.sport_accent))
            card.addView(text(activity, title.ifBlank { file?.name ?: "Video" }, 15f, true, R.color.sport_text))
            card.setOnClickListener { if (file != null) openClip(activity, title, file, reels) }
            body.addView(card)
        }
    }

    private fun openClip(activity: Activity, title: String, file: java.io.File, reels: Boolean) {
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

    private fun searchBox(activity: Activity, section: String, league: String, onChange: (String, String) -> Unit): EditText {
        return EditText(activity).apply {
            setText(query)
            hint = "Search team, match, player..."
            setHintTextColor(color(activity, R.color.sport_muted))
            setTextColor(color(activity, R.color.sport_text))
            background = cardBg(activity)
            setPadding(dp(activity, 14), dp(activity, 10), dp(activity, 14), dp(activity, 10))
            layoutParams = marginBottom(activity)
            addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
                override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
                override fun afterTextChanged(s: Editable?) {
                    val next = s?.toString().orEmpty()
                    if (next == query) return
                    query = next
                    onChange(section, league)
                }
            })
        }
    }

    private fun leagueBar(activity: Activity, names: List<String>, selected: String, onPick: (String) -> Unit): HorizontalScrollView {
        val row = LinearLayout(activity).apply { orientation = LinearLayout.HORIZONTAL }
        names.forEach { name ->
            val chip = LinearLayout(activity).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(dp(activity, 8), dp(activity, 6), dp(activity, 12), dp(activity, 6))
                background = round(activity, if (name == selected) R.color.sport_accent else R.color.sport_card, 20)
                layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                    marginEnd = dp(activity, 8)
                }
                setOnClickListener { onPick(name) }
            }
            chip.addView(ImageView(activity).apply {
                setImageBitmap(SportBadges.leagueMark(activity, name, 20))
                layoutParams = LinearLayout.LayoutParams(dp(activity, 22), dp(activity, 22)).apply { marginEnd = dp(activity, 6) }
            })
            chip.addView(text(activity, name, 13f, true, if (name == selected) R.color.sport_accent_text else R.color.sport_text))
            row.addView(chip)
        }
        return HorizontalScrollView(activity).apply {
            isHorizontalScrollBarEnabled = false
            layoutParams = marginBottom(activity)
            addView(row)
        }
    }

    private fun sectionBar(activity: Activity, selected: String, onPick: (String) -> Unit): HorizontalScrollView {
        val row = LinearLayout(activity).apply { orientation = LinearLayout.HORIZONTAL }
        sections.forEach { name ->
            row.addView(pill(activity, name, name == selected).apply { setOnClickListener { onPick(name) } })
        }
        return HorizontalScrollView(activity).apply {
            isHorizontalScrollBarEnabled = false
            layoutParams = marginBottom(activity)
            addView(row)
        }
    }

    private fun crestCol(activity: Activity, club: String, onHero: Boolean) = LinearLayout(activity).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        layoutParams = LinearLayout.LayoutParams(dp(activity, 84), LinearLayout.LayoutParams.WRAP_CONTENT)
        addView(crest(activity, club, 46))
        addView(text(activity, club, 11f, true, if (onHero) R.color.sport_hero_text else R.color.sport_text).apply {
            gravity = Gravity.CENTER
            maxLines = 2
        })
    }

    private fun crest(activity: Activity, club: String, size: Int) = ImageView(activity).apply {
        layoutParams = LinearLayout.LayoutParams(dp(activity, size), dp(activity, size))
        setImageBitmap(SportBadges.crest(activity, club, size))
    }

    private fun emptyCard(activity: Activity, title: String, body: String) = cardColumn(activity).apply {
        addView(text(activity, title, 16f, true, R.color.sport_text))
        addView(text(activity, body, 13f, false, R.color.sport_muted))
    }

    private fun cardColumn(activity: Activity) = LinearLayout(activity).apply {
        orientation = LinearLayout.VERTICAL
        setPadding(dp(activity, 12), dp(activity, 12), dp(activity, 12), dp(activity, 12))
        background = cardBg(activity)
        layoutParams = marginBottom(activity)
    }

    private fun pill(activity: Activity, label: String, active: Boolean) = TextView(activity).apply {
        text = label
        textSize = 12f
        setTypeface(typeface, Typeface.BOLD)
        setTextColor(color(activity, if (active) R.color.sport_accent_text else R.color.sport_text))
        background = round(activity, if (active) R.color.sport_accent else R.color.sport_card_alt, 16)
        setPadding(dp(activity, 10), dp(activity, 6), dp(activity, 10), dp(activity, 6))
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
            marginEnd = dp(activity, 6)
        }
    }

    private fun text(activity: Activity, value: String, size: Float, bold: Boolean, colorId: Int) = TextView(activity).apply {
        text = value
        textSize = size
        setTextColor(color(activity, colorId))
        if (bold) setTypeface(typeface, Typeface.BOLD)
        setPadding(0, dp(activity, 2), 0, dp(activity, 2))
    }

    private fun cardBg(activity: Activity) = GradientDrawable().apply {
        setColor(color(activity, R.color.sport_card))
        cornerRadius = dp(activity, 18).toFloat()
        setStroke(dp(activity, 1), color(activity, R.color.sport_stroke))
    }

    private fun round(activity: Activity, colorId: Int, radius: Int) = GradientDrawable().apply {
        setColor(color(activity, colorId))
        cornerRadius = dp(activity, radius).toFloat()
    }

    private fun marginBottom(activity: Activity) = LinearLayout.LayoutParams(
        LinearLayout.LayoutParams.MATCH_PARENT,
        LinearLayout.LayoutParams.WRAP_CONTENT,
    ).apply { bottomMargin = dp(activity, 10) }

    private fun zoneColor(pos: Int, size: Int): Int = when {
        pos in 1..4 -> 0xFFC4FF2B.toInt()
        pos in 5..6 -> 0xFFFFC107.toInt()
        size >= 10 && pos > size - 3 -> 0xFFE53935.toInt()
        else -> 0x00000000
    }

    private fun color(activity: Activity, id: Int) = ContextCompat.getColor(activity, id)
    private fun dp(activity: Activity, value: Int) = Ui.dp(activity, value)
}
