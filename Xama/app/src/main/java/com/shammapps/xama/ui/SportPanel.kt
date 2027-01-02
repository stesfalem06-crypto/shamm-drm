package com.shammapps.xama.ui

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.graphics.BitmapFactory
import android.graphics.drawable.GradientDrawable
import android.os.Handler
import android.os.Looper
import android.text.Editable
import android.text.TextWatcher
import android.util.LruCache
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import androidx.core.content.ContextCompat
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.google.android.material.bottomsheet.BottomSheetDialog
import com.shammapps.xama.R
import com.shammapps.xama.data.LibraryCache
import com.shammapps.xama.data.LocalVideo
import com.shammapps.xama.sport.SportArt
import com.shammapps.xama.sport.SportBadges
import com.shammapps.xama.sport.SportFixture
import com.shammapps.xama.sport.SportLang
import com.shammapps.xama.sport.SportLeagues
import com.shammapps.xama.sport.SportNames
import com.shammapps.xama.sport.SportNews
import com.shammapps.xama.sport.SportPack
import com.shammapps.xama.sport.SportRow
import com.shammapps.xama.sport.SportSections
import com.shammapps.xama.sport.SportStat
import com.shammapps.xama.sport.SportStore
import com.shammapps.xama.sport.SportType
import com.shammapps.xama.sport.SportVideoScan
import com.shammapps.xama.util.ThumbLoader
import java.io.File
import java.util.concurrent.Executors

/** Offline Sport hub with Tigrinya / English, recycled rows, and graphical news. */
object SportPanel {
    const val SEARCH_TAG = "sport_search"
    var query: String = ""
    private val io = Executors.newSingleThreadExecutor()
    private val main = Handler(Looper.getMainLooper())
    private val photoCache = LruCache<String, android.graphics.Bitmap>(16)
    @Volatile private var scanned: List<com.shammapps.xama.sport.SportVideo> = emptyList()
    @Volatile private var scanAt = 0L
    private var liveHost: Host? = null

    fun bind(
        context: Context,
        panel: ViewGroup,
        section: String,
        league: String,
        onChange: (section: String, league: String) -> Unit,
    ) {
        val host = ensureHost(context, panel)
        val state = host.tag as Host
        liveHost = state
        state.section = SportSections.normalize(section)
        state.league = league
        state.onChange = onChange
        paintChrome(context, state)
        renderList(context, state)
        maybeScan(context, state)
        restoreSearch(state)
    }

    fun searchField(panel: ViewGroup): EditText? =
        panel.findViewWithTag(SEARCH_TAG)

    private class Host(
        val chrome: LinearLayout,
        val list: RecyclerView,
        val adapter: SportAdapter,
        var section: String,
        var league: String,
        var onChange: (String, String) -> Unit,
        var search: EditText? = null,
        var pack: SportPack? = null,
        var chromeLang: String = "",
        var searchWanted: Boolean = false,
        var searchSel: Int = 0,
    )

    private fun ensureHost(context: Context, panel: ViewGroup): ViewGroup {
        if (panel.tag is Host && panel.childCount >= 2) return panel
        panel.removeAllViews()
        panel.setBackgroundColor(color(context, R.color.sport_bg))
        val chrome = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(context, 12), dp(context, 8), dp(context, 12), dp(context, 4))
        }
        val list = RecyclerView(context).apply {
            layoutManager = LinearLayoutManager(context)
            setHasFixedSize(true)
            itemAnimator = null
            isFocusable = false
            isFocusableInTouchMode = false
            descendantFocusability = ViewGroup.FOCUS_AFTER_DESCENDANTS
            setPadding(dp(context, 12), 0, dp(context, 12), dp(context, 16))
            clipToPadding = false
        }
        val adapter = SportAdapter(context)
        list.adapter = adapter
        panel.addView(chrome, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        panel.addView(list, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        panel.tag = Host(chrome, list, adapter, SportSections.FIXTURES, "All", { _, _ -> })
        return panel
    }

    private fun paintChrome(context: Context, state: Host) {
        val ti = SportLang.tigrinya(context)
        val lang = if (ti) SportLang.TI else SportLang.EN
        val pack = SportStore.load(context)
        state.pack = pack
        val leagues = listOf("All") + SportLeagues.present(pack)
        val selected = if (state.league == "All" || state.league in leagues) state.league else "All"
        state.league = selected
        rememberSearch(state)

        val existing = state.search
        if (existing != null && existing.parent != null && state.chromeLang == lang && state.chrome.childCount > 0) {
            existing.hint = SportLang.t(context, "search")
            return
        }

        state.chrome.removeAllViews()
        val top = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        val search = existing ?: EditText(context).apply {
            tag = SEARCH_TAG
            setText(query)
            setHintTextColor(color(context, R.color.sport_muted))
            setTextColor(color(context, R.color.sport_text))
            background = cardBg(context)
            setPadding(dp(context, 14), dp(context, 10), dp(context, 14), dp(context, 10))
            minHeight = dp(context, 44)
            isSingleLine = true
            maxLines = 1
            isFocusable = true
            isFocusableInTouchMode = true
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) {}
                override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {}
                override fun afterTextChanged(s: Editable?) {
                    val next = s?.toString().orEmpty()
                    if (next == query) return
                    query = next
                    state.searchWanted = true
                    state.searchSel = state.search?.selectionStart?.coerceAtLeast(0) ?: next.length
                    renderList(context, state)
                    restoreSearch(state)
                }
            })
            setOnFocusChangeListener { _, hasFocus ->
                if (hasFocus) state.searchWanted = true
            }
        }
        if (search.parent != null) (search.parent as ViewGroup).removeView(search)
        search.hint = SportLang.t(context, "search")
        SportType.apply(search, ti)
        state.search = search
        state.chromeLang = lang
        top.addView(search)
        top.addView(langSwitch(context, state, ti))
        state.chrome.addView(top)
        state.chrome.setPadding(dp(context, 12), dp(context, 6), dp(context, 12), dp(context, 2))
    }

    private fun rememberSearch(state: Host) {
        val search = state.search ?: return
        if (search.hasFocus()) {
            state.searchWanted = true
            state.searchSel = search.selectionStart.coerceAtLeast(0)
        }
    }

    private fun restoreSearch(state: Host) {
        val search = state.search ?: return
        if (!state.searchWanted) return
        fun applyFocus() {
            if (!search.hasFocus()) search.requestFocus()
            val end = search.text?.length ?: 0
            val sel = state.searchSel.coerceIn(0, end)
            if (search.selectionStart != sel) search.setSelection(sel)
            val imm = search.context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
            imm?.showSoftInput(search, InputMethodManager.SHOW_IMPLICIT)
        }
        applyFocus()
        search.post { applyFocus() }
    }

    private fun langSwitch(context: Context, state: Host, ti: Boolean): View {
        val row = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            setPadding(dp(context, 6), 0, 0, 0)
        }
        fun chip(label: String, code: String, active: Boolean) = TextView(context).apply {
            text = label
            textSize = 13f
            minHeight = dp(context, 44)
            minWidth = dp(context, 60)
            gravity = Gravity.CENTER
            maxLines = 1
            setPadding(dp(context, 12), dp(context, 8), dp(context, 12), dp(context, 8))
            SportType.apply(this, true, bold = true)
            setTextColor(color(context, if (active) R.color.sport_accent_text else R.color.sport_text))
            background = round(context, if (active) R.color.sport_accent else R.color.sport_card, 16)
            setOnClickListener {
                SportLang.set(context, code)
                state.onChange(state.section, state.league)
            }
        }
        row.addView(chip("ትግርኛ", SportLang.TI, ti))
        row.addView(chip("EN", SportLang.EN, !ti).apply {
            (layoutParams as? LinearLayout.LayoutParams)?.marginStart = dp(context, 4)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginStart = dp(context, 4)
            }
        })
        return row
    }

    private fun leagueBar(context: Context, names: List<String>, selected: String, ti: Boolean, onPick: (String) -> Unit): HorizontalScrollView {
        val row = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        names.forEach { name ->
            val chip = LinearLayout(context).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                minimumHeight = dp(context, 44)
                setPadding(dp(context, 10), dp(context, 8), dp(context, 12), dp(context, 8))
                background = round(context, if (name == selected) R.color.sport_accent else R.color.sport_card, 20)
                layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                    marginEnd = dp(context, 8)
                    topMargin = dp(context, 8)
                }
                setOnClickListener { onPick(name) }
            }
            chip.addView(ImageView(context).apply {
                setImageBitmap(SportBadges.leagueMark(context, name, 20))
                layoutParams = LinearLayout.LayoutParams(dp(context, 22), dp(context, 22)).apply { marginEnd = dp(context, 6) }
            })
            chip.addView(text(context, if (name == "All") SportLang.t(context, "all") else SportNames.league(name, ti), 13f, true, if (name == selected) R.color.sport_accent_text else R.color.sport_text, ti))
            row.addView(chip)
        }
        return HorizontalScrollView(context).apply {
            isHorizontalScrollBarEnabled = false
            addView(row)
        }
    }

    private fun sectionGrid(context: Context, selected: String, ti: Boolean, onPick: (String) -> Unit): View {
        val grid = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(0, dp(context, 8), 0, dp(context, 4))
        }
        SportSections.all.chunked(3).forEach { rowKeys ->
            val row = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
            rowKeys.forEach { key ->
                val cell = LinearLayout(context).apply {
                    orientation = LinearLayout.VERTICAL
                    gravity = Gravity.CENTER
                    minimumHeight = dp(context, 56)
                    setPadding(dp(context, 4), dp(context, 6), dp(context, 4), dp(context, 6))
                    background = round(context, if (key == selected) R.color.sport_accent else R.color.sport_card, 16)
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                        marginEnd = dp(context, 6)
                        bottomMargin = dp(context, 6)
                    }
                    setOnClickListener { onPick(key) }
                }
                cell.addView(ImageView(context).apply {
                    setImageResource(sectionIcon(key))
                    setColorFilter(color(context, if (key == selected) R.color.sport_accent_text else R.color.sport_text))
                    layoutParams = LinearLayout.LayoutParams(dp(context, 22), dp(context, 22))
                })
                cell.addView(text(context, SportLang.sectionLabel(context, key), 12f, true, if (key == selected) R.color.sport_accent_text else R.color.sport_text, ti).apply {
                    gravity = Gravity.CENTER
                    maxLines = 2
                })
                row.addView(cell)
            }
            grid.addView(row)
        }
        return grid
    }

    private fun sectionIcon(key: String) = when (key) {
        SportSections.HIGHLIGHTS -> R.drawable.ic_sport_highlights
        SportSections.REELS -> R.drawable.ic_reels
        SportSections.NEWS -> R.drawable.ic_sport_news
        SportSections.STATS -> R.drawable.ic_sport_stats
        SportSections.TABLE -> R.drawable.ic_sport_table
        else -> R.drawable.ic_sport_matches
    }

    private fun renderList(context: Context, state: Host) {
        val pack = state.pack ?: SportStore.load(context)
        val leagues = listOf("All") + SportLeagues.present(pack)
        state.adapter.submit(listOf(SportItem.Controls(leagues, state.league, state.section)) + buildRows(context, pack, state.section, state.league))
        restoreSearch(state)
    }

    private fun maybeScan(context: Context, state: Host) {
        val needs = state.section == SportSections.HIGHLIGHTS || state.section == SportSections.REELS || state.section == SportSections.NEWS
        if (!needs) return
        val now = System.currentTimeMillis()
        if (now - scanAt < 4000 && scanned.isNotEmpty()) return
        io.execute {
            val found = try { SportVideoScan.scan(context, LibraryCache.items) } catch (_: Exception) { emptyList() }
            scanned = found
            scanAt = System.currentTimeMillis()
            main.post {
                rememberSearch(state)
                renderList(context, state)
                restoreSearch(state)
            }
        }
    }

    private fun buildRows(context: Context, pack: SportPack, section: String, league: String): List<SportItem> {
        val selected = league
        fun keep(itemLeague: String) = SportLeagues.matches(itemLeague, selected, pack.league)
        fun hit(vararg parts: String) = SportLang.matches(query, *parts)
        return when (section) {
            SportSections.HIGHLIGHTS -> mediaRows(
                mergeClips(
                    pack.highlights.filter { keep(it.league) && hit(it.title, it.league, SportNames.league(it.league, true)) }.map {
                        Clip(it.title, SportStore.clipFile(SportStore.highlightDirs(context), it.file), it.league)
                    },
                    detected(SportVideoScan.HIGHLIGHTS, selected) { hit(*it) },
                ),
                reels = false,
                emptyTitle = SportLang.t(context, "no_highlights"),
            )
            SportSections.REELS -> mediaRows(
                mergeClips(
                    pack.reels.filter { keep(it.league) && hit(it.title, it.league, SportNames.league(it.league, true)) }.map {
                        Clip(it.title, SportStore.clipFile(SportStore.reelDirs(context), it.file), it.league)
                    },
                    detected(SportVideoScan.REELS, selected) { hit(*it) },
                ),
                reels = true,
                emptyTitle = SportLang.t(context, "no_reels"),
            )
            SportSections.NEWS -> newsRows(context, pack, selected)
            SportSections.STATS -> {
                val rows = pack.stats.filter { keep(it.league) && hit(it.player, it.team, it.league, SportNames.club(it.team, true), SportNames.league(it.league, true)) }
                    .sortedByDescending { it.goals }
                if (rows.isEmpty()) listOf(SportItem.Empty(SportLang.t(context, "no_stats"), SportLang.t(context, "no_matches_body")))
                else {
                    val leader = rows.maxOf { it.goals }.coerceAtLeast(1)
                    rows.mapIndexed { index, stat -> SportItem.Stat(index + 1, stat, leader) }
                }
            }
            SportSections.TABLE -> {
                val groups = pack.table.filter { keep(it.league) && hit(it.team, it.league, SportNames.club(it.team, true), SportNames.league(it.league, true)) }
                    .groupBy { it.league.ifBlank { pack.league }.ifBlank { "League" } }
                if (groups.isEmpty()) listOf(SportItem.Empty(SportLang.t(context, "no_table"), SportLang.t(context, "no_matches_body")))
                else groups.flatMap { (name, rows) -> listOf(SportItem.Table(name, rows)) }
            }
            else -> {
                val items = pack.fixtures.filter {
                    keep(it.league) && hit(it.home, it.away, it.league, it.status, SportNames.club(it.home, true), SportNames.club(it.away, true), SportNames.league(it.league, true), SportLang.status(true, it.status), SportLang.status(false, it.status))
                }
                if (items.isEmpty()) listOf(SportItem.Empty(SportLang.t(context, "no_matches"), SportLang.t(context, "no_matches_body")))
                else {
                    val featured = items.filter { it.score.isBlank() }.ifEmpty { items }.take(6)
                    listOf(SportItem.Heading(SportLang.t(context, "featured")), SportItem.Heroes(featured, pack.league)) +
                        listOf(SportItem.Heading(SportLang.t(context, "schedule"))) +
                        items.map { SportItem.Match(it, pack.league) }
                }
            }
        }
    }

    private fun newsRows(context: Context, pack: SportPack, selected: String): List<SportItem> {
        fun keep(itemLeague: String) = SportLeagues.matches(itemLeague, selected, pack.league)
        fun hit(vararg parts: String) = SportLang.matches(query, *parts)
        val videos = detected(SportVideoScan.NEWS, selected) { hit(*it) }
        val news = pack.news.filter {
            keep(it.league) && hit(
                it.title, it.body, it.league, it.titleTi, it.bodyTi,
                SportNames.league(it.league, true),
                SportLang.headline(it, true), SportLang.story(it, true),
            )
        }
        if (videos.isEmpty() && news.isEmpty()) {
            return listOf(SportItem.Empty(SportLang.t(context, "no_news"), SportLang.t(context, "no_news_body")))
        }
        val out = ArrayList<SportItem>()
        if (news.isNotEmpty()) {
            out += SportItem.Lead(news.first(), pack.league)
            news.drop(1).forEach { out += SportItem.Story(it, pack.league) }
        }
        if (videos.isNotEmpty()) {
            out += SportItem.Heading(SportLang.t(context, "video_news"))
            videos.forEach { out += SportItem.Media(it, reels = false) }
        }
        return out
    }

    private fun mediaRows(items: List<Clip>, reels: Boolean, emptyTitle: String): List<SportItem> {
        if (items.isEmpty()) return listOf(SportItem.Empty(emptyTitle, ""))
        return items.map { SportItem.Media(it, reels) }
    }

    private fun detected(kind: String, league: String, hit: (Array<out String>) -> Boolean): List<Clip> {
        return scanned.filter { it.kind == kind }
            .filter { league == "All" || it.league.isBlank() || it.league.equals(league, true) }
            .filter { hit(arrayOf(it.title, it.league, it.path, SportNames.league(it.league, true))) }
            .map { Clip(it.title, it.path.takeIf { path -> path.isNotBlank() }?.let { path -> File(path) }, it.league) }
    }

    private fun mergeClips(packed: List<Clip>, found: List<Clip>): List<Clip> {
        val seen = HashSet<String>()
        val out = ArrayList<Clip>()
        for (item in packed + found) {
            val key = item.file?.absolutePath?.lowercase() ?: item.title.lowercase()
            if (seen.add(key)) out += item
        }
        return out
    }

    data class Clip(val title: String, val file: File?, val league: String)

    sealed class SportItem {
        data class Controls(val leagues: List<String>, val league: String, val section: String) : SportItem()
        data class Heading(val title: String) : SportItem()
        data class Heroes(val matches: List<SportFixture>, val packLeague: String) : SportItem()
        data class Match(val match: SportFixture, val packLeague: String) : SportItem()
        data class Table(val league: String, val rows: List<SportRow>) : SportItem()
        data class Stat(val rank: Int, val stat: SportStat, val leader: Int) : SportItem()
        data class Lead(val news: SportNews, val packLeague: String) : SportItem()
        data class Story(val news: SportNews, val packLeague: String) : SportItem()
        data class Media(val clip: Clip, val reels: Boolean) : SportItem()
        data class Empty(val title: String, val body: String) : SportItem()
    }

    private class SportAdapter(private val context: Context) : RecyclerView.Adapter<RecyclerView.ViewHolder>() {
        private var items: List<SportItem> = emptyList()

        fun submit(next: List<SportItem>) {
            items = next
            notifyDataSetChanged()
        }

        override fun getItemCount() = items.size
        override fun getItemViewType(position: Int) = when (items[position]) {
            is SportItem.Controls -> 0
            is SportItem.Heading -> 1
            is SportItem.Heroes -> 2
            is SportItem.Match -> 3
            is SportItem.Table -> 4
            is SportItem.Stat -> 5
            is SportItem.Lead -> 6
            is SportItem.Story -> 7
            is SportItem.Media -> 8
            is SportItem.Empty -> 9
        }

        override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): RecyclerView.ViewHolder {
            val box = LinearLayout(context).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = RecyclerView.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            }
            return object : RecyclerView.ViewHolder(box) {}
        }

        override fun onBindViewHolder(holder: RecyclerView.ViewHolder, position: Int) {
            val box = holder.itemView as LinearLayout
            box.removeAllViews()
            when (val item = items[position]) {
                is SportItem.Controls -> {
                    val ti = SportLang.tigrinya(context)
                    val host = liveHost
                    box.addView(text(context, if ((host?.pack ?: SportStore.load(context)).sample) SportLang.t(context, "sample_pack") else SportLang.t(context, "offline_pack"), 12f, false, R.color.sport_muted, ti))
                    box.addView(leagueBar(context, item.leagues, item.league, ti) { picked ->
                        host?.onChange?.invoke(item.section, picked)
                    })
                    box.addView(sectionGrid(context, item.section, ti) { picked ->
                        host?.onChange?.invoke(picked, item.league)
                    })
                }
                is SportItem.Heading -> box.addView(text(context, item.title, 16f, true, R.color.sport_text, SportLang.tigrinya(context)).apply {
                    setPadding(0, dp(context, 8), 0, dp(context, 6))
                })
                is SportItem.Heroes -> box.addView(heroRail(context, item.matches, item.packLeague))
                is SportItem.Match -> box.addView(matchRow(context, item.match, item.packLeague))
                is SportItem.Table -> box.addView(tableCard(context, item.league, item.rows))
                is SportItem.Stat -> box.addView(statCard(context, item.rank, item.stat, item.leader))
                is SportItem.Lead -> box.addView(leadCard(context, item.news, item.packLeague))
                is SportItem.Story -> box.addView(newsCard(context, item.news, item.packLeague))
                is SportItem.Media -> box.addView(mediaCard(context, item.clip, item.reels))
                is SportItem.Empty -> box.addView(emptyCard(context, item.title, item.body.ifBlank { SportLang.t(context, "sync_videos") }))
            }
        }
    }

    private fun heroRail(context: Context, matches: List<SportFixture>, packLeague: String): View {
        val rail = LinearLayout(context).apply { orientation = LinearLayout.HORIZONTAL }
        matches.forEach { rail.addView(heroCard(context, it, packLeague)) }
        return HorizontalScrollView(context).apply {
            isHorizontalScrollBarEnabled = false
            addView(rail)
        }
    }

    private fun heroCard(context: Context, match: SportFixture, packLeague: String): View {
        val ti = SportLang.tigrinya(context)
        val card = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(context, 16), dp(context, 14), dp(context, 16), dp(context, 14))
            background = round(context, R.color.sport_hero, 20)
            layoutParams = LinearLayout.LayoutParams(dp(context, 280), LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginEnd = dp(context, 10)
            }
            setOnClickListener { showMatch(context, match, packLeague) }
        }
        card.addView(text(context, SportNames.league(match.league.ifBlank { packLeague }, ti), 12f, true, R.color.sport_hero_text, ti))
        val row = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(context, 10), 0, dp(context, 8))
        }
        row.addView(crestCol(context, match.home, true))
        val center = when {
            match.score.isNotBlank() -> match.score
            match.kickoff.isNotBlank() -> SportLang.kickoffTime(match.kickoff)
            else -> SportLang.t(context, "vs")
        }
        row.addView(text(context, center, if (match.score.isBlank() && match.kickoff.isNotBlank()) 20f else 26f, true, R.color.sport_hero_text, ti).apply {
            gravity = Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(crestCol(context, match.away, true))
        card.addView(row)
        val whenText = listOf(
            SportLang.kickoffDate(ti, match.kickoff),
            SportLang.status(context, match.status),
        ).filter { it.isNotBlank() }.joinToString(" · ")
        card.addView(text(context, whenText, 12f, true, R.color.sport_hero_text, ti))
        return card
    }

    private fun matchRow(context: Context, match: SportFixture, packLeague: String): View {
        val ti = SportLang.tigrinya(context)
        val card = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(context, 12), dp(context, 12), dp(context, 12), dp(context, 12))
            background = cardBg(context)
            layoutParams = marginBottom(context)
            minimumHeight = dp(context, 72)
            setOnClickListener { showMatch(context, match, packLeague) }
        }
        val meta = LinearLayout(context).apply { gravity = Gravity.CENTER_VERTICAL }
        meta.addView(text(context, SportNames.league(match.league.ifBlank { packLeague }, ti), 11f, true, R.color.sport_accent, ti).apply {
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        meta.addView(text(context, SportLang.status(context, match.status).ifBlank { SportLang.kickoff(context, match.kickoff) }, 11f, true, R.color.sport_muted, ti))
        card.addView(meta)
        val row = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(context, 8), 0, 0)
        }
        row.addView(crest(context, match.home, 36))
        row.addView(text(context, SportNames.club(match.home, ti), 14f, true, R.color.sport_text, ti).apply {
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(context, 8), 0, dp(context, 6), 0)
            maxLines = 2
        })
        val center = match.score.ifBlank { SportLang.kickoff(context, match.kickoff).ifBlank { SportLang.t(context, "vs") } }
        row.addView(pill(context, center, active = match.score.isNotBlank(), ti))
        row.addView(text(context, SportNames.club(match.away, ti), 14f, true, R.color.sport_text, ti).apply {
            gravity = Gravity.END
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(context, 6), 0, dp(context, 8), 0)
            maxLines = 2
        })
        row.addView(crest(context, match.away, 36))
        card.addView(row)
        return card
    }

    private fun showMatch(context: Context, match: SportFixture, packLeague: String) {
        val activity = context as? Activity ?: return
        val ti = SportLang.tigrinya(context)
        val dialog = BottomSheetDialog(activity)
        val box = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 20), dp(activity, 18), dp(activity, 20), dp(activity, 24))
            setBackgroundColor(color(activity, R.color.sport_bg))
        }
        box.addView(text(activity, SportNames.league(match.league.ifBlank { packLeague }, ti), 13f, true, R.color.sport_muted, ti))
        val row = LinearLayout(activity).apply { gravity = Gravity.CENTER_VERTICAL; setPadding(0, dp(activity, 12), 0, dp(activity, 12)) }
        row.addView(crestCol(activity, match.home, false))
        row.addView(text(activity, match.score.ifBlank { SportLang.t(activity, "vs") }, 28f, true, R.color.sport_text, ti).apply {
            gravity = Gravity.CENTER
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        row.addView(crestCol(activity, match.away, false))
        box.addView(row)
        box.addView(text(activity, listOf(SportLang.kickoff(activity, match.kickoff), SportLang.status(activity, match.status)).filter { it.isNotBlank() }.joinToString(" · "), 14f, false, R.color.sport_muted, ti))
        dialog.setContentView(box)
        dialog.show()
    }

    private fun tableCard(context: Context, league: String, rows: List<SportRow>): View {
        val ti = SportLang.tigrinya(context)
        val card = cardColumn(context)
        card.addView(text(context, SportNames.league(league, ti), 16f, true, R.color.sport_text, ti))
        val head = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(context, 6), 0, dp(context, 4))
        }
        head.addView(text(context, "#", 11f, true, R.color.sport_muted, ti).apply { width = dp(context, 28) })
        head.addView(text(context, SportLang.t(context, "club"), 11f, true, R.color.sport_muted, ti).apply {
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        listOf("played", "won", "drawn", "lost", "gd", "pts").forEach { key ->
            head.addView(text(context, SportLang.t(context, key), 11f, true, R.color.sport_muted, ti).apply {
                width = dp(context, 22)
                gravity = Gravity.CENTER
            })
        }
        card.addView(head)
        val size = rows.size
        rows.sortedBy { it.pos }.forEach { row ->
            val line = LinearLayout(context).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(0, dp(context, 7), 0, dp(context, 7))
                minimumHeight = dp(context, 40)
            }
            val bar = View(context).apply {
                layoutParams = LinearLayout.LayoutParams(dp(context, 4), dp(context, 22)).apply { marginEnd = dp(context, 6) }
                setBackgroundColor(zoneColor(row.pos, size))
            }
            line.addView(bar)
            line.addView(text(context, row.pos.toString(), 13f, true, R.color.sport_text, ti).apply { width = dp(context, 18) })
            line.addView(crest(context, row.team, 22))
            line.addView(text(context, SportNames.club(row.team, ti), 13f, false, R.color.sport_text, ti).apply {
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                setPadding(dp(context, 6), 0, 0, 0)
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
            })
            listOf(row.p, row.w, row.d, row.l, row.gd).forEach { value ->
                line.addView(text(context, value.toString(), 12f, false, R.color.sport_muted, ti).apply {
                    width = dp(context, 22)
                    gravity = Gravity.CENTER
                })
            }
            line.addView(text(context, row.pts.toString(), 14f, true, R.color.sport_text, ti).apply {
                width = dp(context, 22)
                gravity = Gravity.CENTER
            })
            card.addView(line)
        }
        card.addView(text(context, SportLang.t(context, "table_legend"), 11f, false, R.color.sport_muted, ti))
        card.addView(text(context, SportLang.t(context, "zone_legend"), 11f, false, R.color.sport_muted, ti))
        return card
    }

    private fun statCard(context: Context, rank: Int, stat: SportStat, leader: Int): View {
        val ti = SportLang.tigrinya(context)
        val card = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(context, 12), dp(context, 12), dp(context, 12), dp(context, 12))
            background = cardBg(context)
            layoutParams = marginBottom(context)
        }
        card.addView(text(context, "#$rank", 16f, true, if (rank <= 3) R.color.sport_accent else R.color.sport_muted, ti).apply {
            width = dp(context, 36)
        })
        card.addView(ImageView(context).apply {
            layoutParams = LinearLayout.LayoutParams(dp(context, 46), dp(context, 46))
            setImageBitmap(SportBadges.crest(context, stat.team.ifBlank { stat.player }, 46))
        })
        val info = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(context, 10), 0, dp(context, 8), 0)
        }
        info.addView(text(context, stat.player, 15f, true, R.color.sport_text, ti))
        info.addView(text(context, SportNames.club(stat.team, ti), 12f, false, R.color.sport_muted, ti))
        val chips = LinearLayout(context)
        chips.addView(pill(context, "${SportLang.t(context, "assists")} ${stat.assists}", false, ti))
        chips.addView(pill(context, "${SportLang.t(context, "apps")} ${stat.appearances}", false, ti))
        if (stat.rating > 0.0) chips.addView(pill(context, "${SportLang.t(context, "rating")} ${stat.rating}", false, ti))
        info.addView(chips)
        val track = FrameLayout(context).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(context, 6)).apply { topMargin = dp(context, 6) }
            background = round(context, R.color.sport_card_alt, 4)
        }
        track.addView(View(context).apply {
            background = round(context, R.color.sport_lime, 4)
            layoutParams = FrameLayout.LayoutParams(dp(context, (120 * stat.goals / leader).coerceAtLeast(8)), dp(context, 6))
        })
        info.addView(track)
        card.addView(info)
        val goals = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER }
        goals.addView(text(context, stat.goals.toString(), 26f, true, R.color.sport_text, ti).apply { gravity = Gravity.CENTER })
        goals.addView(text(context, SportLang.t(context, "goals"), 11f, true, R.color.sport_muted, ti).apply { gravity = Gravity.CENTER })
        card.addView(goals)
        return card
    }

    private fun leadCard(context: Context, news: SportNews, packLeague: String): View {
        val ti = SportLang.tigrinya(context)
        val card = cardColumn(context)
        val art = ImageView(context).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(context, 176))
            scaleType = ImageView.ScaleType.CENTER_CROP
            background = round(context, R.color.sport_hero, 16)
        }
        bindNewsArt(context, news, packLeague, art, 720, 360, compact = false)
        card.addView(art)
        card.addView(badgeRow(context, news, packLeague, ti))
        card.addView(text(context, SportLang.headline(news, ti), 20f, true, R.color.sport_text, ti).apply { maxLines = 3 })
        card.addView(text(context, SportLang.story(news, ti), 14f, false, R.color.sport_muted, ti).apply { maxLines = 3 })
        card.addView(text(context, SportLang.t(context, "read_more"), 13f, true, R.color.sport_accent, ti))
        card.setOnClickListener { showArticle(context, news, packLeague) }
        return card
    }

    private fun newsCard(context: Context, news: SportNews, packLeague: String): View {
        val ti = SportLang.tigrinya(context)
        val card = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(dp(context, 10), dp(context, 10), dp(context, 10), dp(context, 10))
            background = cardBg(context)
            layoutParams = marginBottom(context)
            setOnClickListener { showArticle(context, news, packLeague) }
        }
        val art = ImageView(context).apply {
            layoutParams = LinearLayout.LayoutParams(dp(context, 108), dp(context, 108))
            scaleType = ImageView.ScaleType.CENTER_CROP
            background = round(context, R.color.sport_hero, 14)
        }
        bindNewsArt(context, news, packLeague, art, 320, 320, compact = true)
        card.addView(art)
        val info = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setPadding(dp(context, 10), 0, 0, 0)
        }
        info.addView(badgeRow(context, news, packLeague, ti))
        info.addView(text(context, SportLang.headline(news, ti), 15f, true, R.color.sport_text, ti).apply { maxLines = 3 })
        info.addView(text(context, SportLang.story(news, ti), 13f, false, R.color.sport_muted, ti).apply { maxLines = 2 })
        card.addView(info)
        return card
    }

    private fun badgeRow(context: Context, news: SportNews, packLeague: String, ti: Boolean): View {
        val row = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(context, 8), 0, dp(context, 4))
        }
        val league = news.league.ifBlank { packLeague }
        row.addView(ImageView(context).apply {
            setImageBitmap(SportBadges.leagueMark(context, league, 18))
            layoutParams = LinearLayout.LayoutParams(dp(context, 18), dp(context, 18)).apply { marginEnd = dp(context, 6) }
        })
        row.addView(text(context, SportNames.league(league, ti), 11f, true, R.color.sport_accent, ti))
        row.addView(text(context, "  ·  ${SportLang.newsDate(context, news.date)}", 11f, false, R.color.sport_muted, ti))
        return row
    }

    private fun bindNewsArt(context: Context, news: SportNews, packLeague: String, view: ImageView, w: Int, h: Int, compact: Boolean) {
        val shownLeague = SportNames.league(news.league.ifBlank { packLeague }, SportLang.tigrinya(context))
        view.setImageBitmap(SportArt.bitmap(context, news, packLeague, w, h, shownLeague, compact))
        view.clipToOutline = true
        val local = SportStore.imageFile(context, news.image) ?: return
        photoCache.get(local.absolutePath)?.let {
            view.setImageBitmap(it)
            return
        }
        io.execute {
            val bmp = try { BitmapFactory.decodeFile(local.absolutePath) } catch (_: Exception) { null } ?: return@execute
            photoCache.put(local.absolutePath, bmp)
            main.post { view.setImageBitmap(bmp) }
        }
    }

    private fun showArticle(context: Context, news: SportNews, packLeague: String) {
        val activity = context as? Activity ?: return
        val ti = SportLang.tigrinya(context)
        val dialog = BottomSheetDialog(activity)
        val scroll = android.widget.ScrollView(activity)
        val box = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(activity, 16), dp(activity, 16), dp(activity, 16), dp(activity, 28))
            setBackgroundColor(color(activity, R.color.sport_bg))
        }
        val art = ImageView(activity).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(activity, 188))
            scaleType = ImageView.ScaleType.CENTER_CROP
            background = round(activity, R.color.sport_hero, 18)
        }
        bindNewsArt(activity, news, packLeague, art, 800, 400, compact = false)
        box.addView(art)
        box.addView(badgeRow(activity, news, packLeague, ti))
        box.addView(text(activity, SportLang.headline(news, ti), 22f, true, R.color.sport_text, ti))
        box.addView(text(activity, SportLang.story(news, ti), 16f, false, R.color.sport_text, ti).apply {
            setPadding(0, dp(activity, 8), 0, dp(activity, 12))
        })
        box.addView(pill(activity, SportLang.t(activity, "close"), true, ti).apply {
            gravity = Gravity.CENTER
            minHeight = dp(activity, 48)
            setOnClickListener { dialog.dismiss() }
        })
        scroll.addView(box)
        dialog.setContentView(scroll)
        dialog.show()
    }

    private fun mediaCard(context: Context, clip: Clip, reels: Boolean): View {
        val ti = SportLang.tigrinya(context)
        val card = cardColumn(context)
        val frame = FrameLayout(context).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(context, if (reels) 220 else 168))
            background = round(context, R.color.sport_card_alt, 16)
        }
        val image = ImageView(context).apply {
            layoutParams = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
            scaleType = ImageView.ScaleType.CENTER_CROP
        }
        frame.addView(image)
        if (clip.file == null) {
            image.setImageBitmap(SportBadges.leagueMark(context, clip.league.ifBlank { "All" }, 56))
        }
        frame.addView(ImageView(context).apply {
            setImageResource(R.drawable.ic_sport_play)
            background = round(context, R.color.sport_lime, 28)
            setPadding(dp(context, 12), dp(context, 12), dp(context, 12), dp(context, 12))
            layoutParams = FrameLayout.LayoutParams(dp(context, 52), dp(context, 52), Gravity.CENTER)
        })
        if (clip.file != null) {
            ThumbLoader.load(
                context,
                LocalVideo(id = clip.file.absolutePath, title = clip.title, filePath = clip.file.absolutePath, isEncrypted = clip.file.name.endsWith(".shammvid", true)),
                image,
                clip.file.absolutePath,
            )
        }
        card.addView(frame)
        card.addView(text(context, SportNames.league(clip.league, ti), 11f, true, R.color.sport_accent, ti))
        card.addView(text(context, clip.title.ifBlank { clip.file?.name ?: SportLang.t(context, "play") }, 15f, true, R.color.sport_text, ti).apply { maxLines = 2 })
        card.setOnClickListener { if (clip.file != null) openClip(context, clip.title, clip.file, reels) }
        return card
    }

    private fun openClip(context: Context, title: String, file: File, reels: Boolean) {
        val activity = context as? Activity ?: return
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
        LibraryCache.update(LibraryCache.items.filter { it.id != video.id } + video)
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

    private fun crestCol(context: Context, club: String, onHero: Boolean) = LinearLayout(context).apply {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER
        layoutParams = LinearLayout.LayoutParams(dp(context, 84), LinearLayout.LayoutParams.WRAP_CONTENT)
        addView(crest(context, club, 46))
        addView(text(context, SportNames.club(club, SportLang.tigrinya(context)), 11f, true, if (onHero) R.color.sport_hero_text else R.color.sport_text, SportLang.tigrinya(context)).apply {
            gravity = Gravity.CENTER
            maxLines = 2
        })
    }

    private fun crest(context: Context, club: String, size: Int) = ImageView(context).apply {
        layoutParams = LinearLayout.LayoutParams(dp(context, size), dp(context, size))
        setImageBitmap(SportBadges.crest(context, club, size))
    }

    private fun emptyCard(context: Context, title: String, body: String) = cardColumn(context).apply {
        addView(text(context, title, 16f, true, R.color.sport_text, SportLang.tigrinya(context)))
        addView(text(context, body, 13f, false, R.color.sport_muted, SportLang.tigrinya(context)))
    }

    private fun cardColumn(context: Context) = LinearLayout(context).apply {
        orientation = LinearLayout.VERTICAL
        setPadding(dp(context, 12), dp(context, 12), dp(context, 12), dp(context, 12))
        background = cardBg(context)
        layoutParams = marginBottom(context)
    }

    private fun pill(context: Context, label: String, active: Boolean, ti: Boolean) = TextView(context).apply {
        text = label
        textSize = 12f
        SportType.apply(this, ti, bold = true)
        setTextColor(color(context, if (active) R.color.sport_accent_text else R.color.sport_text))
        background = round(context, if (active) R.color.sport_accent else R.color.sport_card_alt, 16)
        setPadding(dp(context, 10), dp(context, 6), dp(context, 10), dp(context, 6))
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
            marginEnd = dp(context, 6)
        }
    }

    private fun text(context: Context, value: String, size: Float, bold: Boolean, colorId: Int, ti: Boolean) = TextView(context).apply {
        text = value
        textSize = size
        setTextColor(color(context, colorId))
        SportType.apply(this, ti, bold)
        setPadding(0, dp(context, 2), 0, dp(context, 2))
    }

    private fun cardBg(context: Context) = GradientDrawable().apply {
        setColor(color(context, R.color.sport_card))
        cornerRadius = dp(context, 18).toFloat()
        setStroke(dp(context, 1), color(context, R.color.sport_stroke))
    }

    private fun round(context: Context, colorId: Int, radius: Int) = GradientDrawable().apply {
        setColor(color(context, colorId))
        cornerRadius = dp(context, radius).toFloat()
    }

    private fun marginBottom(context: Context) = LinearLayout.LayoutParams(
        LinearLayout.LayoutParams.MATCH_PARENT,
        LinearLayout.LayoutParams.WRAP_CONTENT,
    ).apply { bottomMargin = dp(context, 10) }

    private fun zoneColor(pos: Int, size: Int): Int = when {
        pos in 1..4 -> 0xFFC4FF2B.toInt()
        pos in 5..6 -> 0xFFFFC107.toInt()
        size >= 10 && pos > size - 3 -> 0xFFE53935.toInt()
        else -> 0x00000000
    }

    private fun color(context: Context, id: Int) = ContextCompat.getColor(context, id)
    private fun dp(context: Context, value: Int) = Ui.dp(context, value)
}
