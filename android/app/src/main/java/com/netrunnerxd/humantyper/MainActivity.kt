package com.netrunnerxd.humantyper

import android.app.Activity
import android.app.AlertDialog
import android.content.ClipboardManager
import android.content.Intent
import android.content.SharedPreferences
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.WindowInsets
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.CheckBox
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.ScrollView

/** Write or paste the text, set the speed and rhythm, and turn the keyboard on. */
class MainActivity : Activity() {
    private lateinit var store: Store
    private lateinit var paper: EditText
    private lateinit var rhythm: RhythmView
    private lateinit var stats: android.widget.TextView
    private lateinit var speed: SpeedRow
    private lateinit var setup: LinearLayout
    private val imm get() = getSystemService(InputMethodManager::class.java)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        store = Store(this)

        val page = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        page.addView(row(this).apply {
            addView(label("HumanTyper", 28f, face = Palette.strong), lp(0, weight = 1f))
            addView(flatButton("Paste") { paste() })
        })

        setup = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        page.addView(setup, lp(top = dp(8)))

        paper = sheet("Paste or write the text you want typed.", 7).apply {
            setText(store.text)
            addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
                override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
                override fun afterTextChanged(s: Editable) { store.text = s.toString(); refresh() }
            })
        }
        rhythm = RhythmView(this)
        stats = label("", 14f, Palette.inkSoft)
        speed = SpeedRow(this, store) { refresh() }
        speed.number.setOnClickListener { askSpeed() }
        speed.number.background = getDrawable(android.R.drawable.list_selector_background)
        page.addView(paper, lp(top = dp(12)))
        page.addView(rhythm, lp(h = dp(52)))
        page.addView(stats, lp(top = dp(8)))
        page.addView(speed, lp(top = dp(4)))

        page.addView(section("Rhythm"))
        setting(page, "Unevenness", 0, 100, store.unevenness, { "$it%" }) { store.unevenness = it }
        setting(page, "Speed drift", 0, 50, store.drift, { "±$it%" }) { store.drift = it }
        setting(page, "Typos", 0, 80, store.typos, { "%.1f%%".format(it / 10.0) }) { store.typos = it }
        page.addView(CheckBox(this).apply {
            text = "Stop to think now and then"
            textSize = 16f
            typeface = Palette.label
            setTextColor(Palette.ink)
            buttonTintList = android.content.res.ColorStateList.valueOf(Palette.ink)
            minHeight = dp(48)
            isChecked = store.thinking
            setOnCheckedChangeListener { _, on -> store.thinking = on; refresh() }
        }, lp(start = -dp(5)))

        page.addView(section("Starting and speed"))
        setting(page, "Countdown", 0, 10, store.countdown, { "$it sec" }) { store.countdown = it }
        setting(page, "Speed step", 1, 100, store.step, { "$it wpm" }) { store.step = it }

        page.addView(section("Try it here"))
        page.addView(label("Tap the page below, switch to the HumanTyper keyboard and press Start typing.", 15f))
        page.addView(sheet("", 4).apply { contentDescription = "Practice page" }, lp(top = dp(8)))

        // The frame takes the padding, so the scroll area really shrinks when the keyboard opens
        // and scrolls the text box being typed into back into view.
        val frame = FrameLayout(this).apply {
            setBackgroundColor(Palette.enamel)
            addView(ScrollView(context).apply { isFillViewport = true; isVerticalScrollBarEnabled = false; addView(page) })
        }
        frame.setOnApplyWindowInsetsListener { v, insets ->
            val p = dp(18)
            if (Build.VERSION.SDK_INT >= 30) {
                val i = insets.getInsets(
                    WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout() or WindowInsets.Type.ime(),
                )
                v.setPadding(p + i.left, dp(10) + i.top, p + i.right, i.bottom)
            } else @Suppress("DEPRECATION") {
                v.setPadding(p, dp(10) + insets.systemWindowInsetTop, p, insets.systemWindowInsetBottom)
            }
            insets
        }
        // Don't open the keyboard as soon as the app starts.
        page.isFocusableInTouchMode = true
        page.setPadding(0, 0, 0, dp(24))
        setContentView(frame)
        refresh()
    }

    /** The keyboard can change the speed and text while this screen is open. */
    private val onStoreChange = SharedPreferences.OnSharedPreferenceChangeListener { _, _ -> speed.post { sync() } }

    override fun onResume() {
        super.onResume()
        store.p.registerOnSharedPreferenceChangeListener(onStoreChange)
        sync()
        refresh()
    }

    override fun onPause() {
        store.p.unregisterOnSharedPreferenceChangeListener(onStoreChange)
        super.onPause()
    }

    private fun sync() {
        if (paper.text.toString() != store.text) paper.setText(store.text)
        if (speed.number.text.toString() != store.wpm.toString()) { speed.refresh(); refresh() }
    }

    /** The keyboard picker is a dialog, so this is how we notice the choice. */
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) showSetup()
    }

    private fun showSetup() {
        setup.removeAllViews()
        val enabled = imm.enabledInputMethodList.any { it.packageName == packageName }
        val chosen = Settings.Secure.getString(contentResolver, Settings.Secure.DEFAULT_INPUT_METHOD)
            ?.startsWith("$packageName/") == true
        when {
            !enabled -> {
                setup.addView(label("HumanTyper types as a keyboard. Turn it on once to use it in any app.", 16f))
                setup.addView(KeyButton(this, "Turn on the keyboard", Palette.key, Palette.keyLip).apply {
                    setOnClickListener { startActivity(Intent(Settings.ACTION_INPUT_METHOD_SETTINGS)) }
                }, lp(h = dp(60), top = dp(10)))
            }
            !chosen -> {
                setup.addView(label("When your text is ready, tap a text box in any app and switch to HumanTyper.", 16f))
                setup.addView(KeyButton(this, "Switch to HumanTyper", Palette.key, Palette.keyLip).apply {
                    setOnClickListener { imm.showInputMethodPicker() }
                }, lp(h = dp(60), top = dp(10)))
            }
            else -> {
                setup.addView(label("Ready. Tap a text box in any app and press Start typing.", 16f))
                setup.addView(flatButton("Use another keyboard") { imm.showInputMethodPicker() }, lp(WRAP_CONTENT, top = dp(4)))
            }
        }
    }

    private fun refresh() {
        rhythm.preview(store.preview(), store.wpm, store.text.isBlank())
        stats.text = if (store.text.isEmpty()) "The strip above shows a sample of your typing rhythm." else store.summary()
    }

    private fun paste() {
        val clip = getSystemService(ClipboardManager::class.java).primaryClip ?: return
        val text = clip.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this) ?: return
        paper.setText(text)
    }

    /** Has its own keypad, because the HumanTyper keyboard has no number keys. */
    private fun askSpeed() {
        var typed = ""
        val shown = label(store.wpm.toString(), 44f, face = Palette.strong).apply { gravity = Gravity.CENTER }
        fun show() { shown.text = typed.ifEmpty { store.wpm.toString() } }

        val pad = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(dp(20), dp(12), dp(20), 0) }
        pad.addView(shown)
        for (line in listOf("123", "456", "789", " 0<")) {
            val keys = LinearLayout(this)
            line.forEachIndexed { i, c ->
                val key = when (c) {
                    ' ' -> View(this)
                    '<' -> flatButton("Delete") { typed = typed.dropLast(1); show() }
                    else -> flatButton(c.toString()) { if (typed.length < 4) typed += c; show() }.apply { textSize = 20f }
                }
                keys.addView(key, lp(0, dp(56), 1f, start = if (i == 0) 0 else dp(8)))
            }
            pad.addView(keys)
        }
        AlertDialog.Builder(this)
            .setTitle("Speed, from ${Store.MIN_WPM} to ${Store.MAX_WPM} words per minute")
            .setView(pad)
            .setPositiveButton("Set speed") { _, _ -> typed.toIntOrNull()?.let { speed.set(it) } }
            .setNegativeButton("Cancel", null)
            .show()
    }

    // ── pieces ──

    private fun section(title: String) = label(title, 21f, face = Palette.strong).apply {
        setPadding(0, dp(26), 0, dp(4))
        if (Build.VERSION.SDK_INT >= 28) isAccessibilityHeading = true
    }

    private fun sheet(hint: String, lines: Int) = EditText(this).apply {
        this.hint = hint
        setHintTextColor(Palette.paperHint)
        setTextColor(Palette.ink)
        setBackgroundColor(Palette.paper)
        typeface = android.graphics.Typeface.MONOSPACE
        textSize = 15f
        gravity = Gravity.TOP
        minLines = lines
        maxLines = lines + 5
        inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
        typeface = android.graphics.Typeface.MONOSPACE
        imeOptions = EditorInfo.IME_FLAG_NO_EXTRACT_UI
        setPadding(dp(14), dp(12), dp(14), dp(12))
        isVerticalScrollBarEnabled = true
        setOnTouchListener { v, _ -> v.parent.requestDisallowInterceptTouchEvent(canScrollVertically(1) || canScrollVertically(-1)); false }
    }

    private fun setting(page: LinearLayout, name: String, min: Int, max: Int, value: Int, show: (Int) -> String, save: (Int) -> Unit) {
        val shown = label(show(value)).apply { gravity = Gravity.END }
        page.addView(row(this).apply {
            addView(label(name), lp(dp(98)))
            addView(slider(name, min, max, value) { save(it); shown.text = show(it); refresh() }, lp(0, weight = 1f))
            addView(shown, lp(dp(66)))
        })
    }
}
