package com.netrunnerxd.humantyper

import android.content.ClipboardManager
import android.content.Intent
import android.inputmethodservice.InputMethodService
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.text.TextUtils
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.LinearLayout
import android.widget.TextView

/**
 * A keyboard that types the saved text by itself. Being a keyboard is what lets it type into
 * any app on Android without extra permissions.
 */
class TyperKeyboard : InputMethodService() {
    private enum class State { IDLE, COUNTDOWN, TYPING, PAUSED }

    private val handler = Handler(Looper.getMainLooper())
    private lateinit var store: Store
    private var state = State.IDLE
    private var plan: TypingPlan? = null
    private var index = 0
    private var position = 0.0 // in average keystrokes, so the speed can change at any moment
    private var lastTick = 0L
    private var secondsLeft = 0

    private var snippet: TextView? = null
    private var status: TextView? = null
    private var rhythm: RhythmView? = null
    private var speed: SpeedRow? = null
    private var start: View? = null
    private var runKeys: View? = null
    private var pause: KeyButton? = null
    private var tools: View? = null

    override fun onCreate() {
        super.onCreate()
        store = Store(this)
    }

    override fun onEvaluateFullscreenMode() = false

    override fun onCreateInputView(): View {
        val side = dp(14)
        val body = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Palette.enamel)
            setPadding(side, dp(6), side, dp(12))
        }
        tools = row(this).apply {
            addView(flatButton("Paste") { paste() })
            addView(flatButton("Edit text") { openApp() }, lp(WRAP_CONTENT, start = dp(8)))
            addView(View(context), lp(0, 1, 1f))
            addView(flatButton("Other keyboard") { switchAway() })
        }
        snippet = label("", 14f).apply {
            typeface = android.graphics.Typeface.MONOSPACE
            setBackgroundColor(Palette.paper)
            setPadding(dp(12), dp(10), dp(12), dp(10))
            setLines(2)
            ellipsize = TextUtils.TruncateAt.END
        }
        rhythm = RhythmView(this)
        status = label("", 14f, Palette.inkSoft).apply { accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE }
        speed = SpeedRow(this, store) { refresh() }
        start = KeyButton(this, "Start typing", Palette.key, Palette.keyLip).apply { setOnClickListener { begin() } }
        pause = KeyButton(this, "Pause", Palette.key, Palette.keyLip).apply { setOnClickListener { togglePause() } }
        val stop = KeyButton(this, "Stop", Palette.red, Palette.redLip).apply { setOnClickListener { finish("Stopped.") } }
        runKeys = LinearLayout(this).apply {
            addView(pause, lp(0, dp(60), 3f))
            addView(stop, lp(0, dp(60), 2f, start = dp(8)))
        }

        body.addView(tools)
        body.addView(snippet, lp(top = dp(4)))
        body.addView(rhythm, lp(h = dp(46)))
        body.addView(status, lp(top = dp(8)))
        body.addView(speed, lp(top = dp(2)))
        body.addView(start, lp(h = dp(60), top = dp(8)))
        body.addView(runKeys, lp(top = dp(8)))

        // Keep the keys above the navigation bar.
        body.setOnApplyWindowInsetsListener { v, insets ->
            val bottom = if (Build.VERSION.SDK_INT >= 30) insets.getInsets(WindowInsets.Type.navigationBars()).bottom
            else @Suppress("DEPRECATION") insets.systemWindowInsetBottom
            v.setPadding(side, dp(6), side, dp(12) + bottom)
            insets
        }
        refresh()
        return body
    }

    /** Dark navigation icons, to stand out on the enamel. */
    override fun onWindowShown() {
        super.onWindowShown()
        if (Build.VERSION.SDK_INT >= 30) {
            val light = WindowInsetsController.APPEARANCE_LIGHT_NAVIGATION_BARS
            window?.window?.insetsController?.setSystemBarsAppearance(light, light)
        }
    }

    override fun onStartInputView(info: EditorInfo?, restarting: Boolean) {
        super.onStartInputView(info, restarting)
        speed?.refresh()
        refresh()
    }

    /** The text box went away: never carry on typing into a different one by itself. */
    override fun onFinishInput() {
        super.onFinishInput()
        interrupt()
    }

    override fun onWindowHidden() {
        super.onWindowHidden()
        interrupt()
    }

    override fun onDestroy() {
        handler.removeCallbacksAndMessages(null)
        super.onDestroy()
    }

    private fun interrupt() {
        when (state) {
            State.TYPING -> {
                handler.removeCallbacks(tick)
                state = State.PAUSED
                refresh("Paused because the text box changed. Tap where the text stopped, then Resume.")
            }
            State.COUNTDOWN -> finish("Stopped.")
            else -> {}
        }
    }

    // ── typing ──

    private fun begin() {
        if (store.text.isEmpty()) { refresh("Paste some text first."); return }
        plan = TypingPlanner.build(store.text, store.options)
        index = 0
        position = 0.0
        secondsLeft = store.countdown
        state = State.COUNTDOWN
        countDown.run()
    }

    private val countDown = object : Runnable {
        override fun run() {
            if (state != State.COUNTDOWN) return
            if (secondsLeft <= 0) { resume(); return }
            refresh("Starting in $secondsLeft.")
            secondsLeft--
            handler.postDelayed(this, 1000)
        }
    }

    private fun resume() {
        state = State.TYPING
        lastTick = SystemClock.uptimeMillis()
        refresh()
        handler.removeCallbacks(tick)
        handler.post(tick)
    }

    private fun togglePause() {
        when (state) {
            State.TYPING -> { handler.removeCallbacks(tick); state = State.PAUSED; refresh("Paused.") }
            State.PAUSED -> resume()
            else -> {}
        }
    }

    private val tick = object : Runnable {
        override fun run() {
            val plan = plan ?: return
            if (state != State.TYPING) return
            val now = SystemClock.uptimeMillis()
            val base = TypingPlan.baseMs(store.wpm)
            // If the phone stalls, carry on at the normal pace instead of catching up in a burst.
            position += (now - lastTick).coerceAtMost(200) / base
            lastTick = now

            while (index < plan.keys.size && plan.times[index] <= position) {
                if (!press(plan.keys[index])) { finish("Couldn't type here. Tap a text box and start again."); return }
                index++
            }
            if (index >= plan.keys.size) {
                finish("Typed %,d characters.".format(plan.netChars))
                return
            }
            rhythm?.follow(plan, position, store.wpm)
            status?.text = "${Store.duration((plan.total - position) * base)} left"
            handler.postDelayed(this, ((plan.times[index] - position) * base).toLong().coerceIn(1, 16))
        }
    }

    private fun press(key: Key): Boolean {
        val ic = currentInputConnection ?: return false
        if (currentInputEditorInfo?.inputType == EditorInfo.TYPE_NULL) { // terminals and games want key events
            when {
                key.backspace -> sendDownUpKeyEvents(KeyEvent.KEYCODE_DEL)
                key.text == "\n" -> sendDownUpKeyEvents(KeyEvent.KEYCODE_ENTER)
                key.text == "\t" -> sendDownUpKeyEvents(KeyEvent.KEYCODE_TAB)
                else -> return ic.commitText(key.text, 1)
            }
            return true
        }
        // A new line is inserted as text, so it can't trigger a Send or Search button.
        return if (key.backspace) ic.deleteSurroundingText(1, 0) else ic.commitText(key.text, 1)
    }

    private fun finish(message: String) {
        handler.removeCallbacksAndMessages(null)
        state = State.IDLE
        plan = null
        refresh(message)
    }

    // ── panel ──

    private fun refresh(message: String? = null) {
        val busy = state != State.IDLE
        start?.visibility = if (busy) View.GONE else View.VISIBLE
        runKeys?.visibility = if (busy) View.VISIBLE else View.GONE
        tools?.visibility = if (busy) View.GONE else View.VISIBLE
        pause?.isEnabled = state == State.TYPING || state == State.PAUSED
        pause?.text = if (state == State.PAUSED) "Resume" else "Pause"

        val text = store.text
        snippet?.text = text.take(300).ifEmpty { "Copy some text, then tap Paste." }
        snippet?.setTextColor(if (text.isEmpty()) Palette.paperHint else Palette.ink)

        val running = plan
        if (busy && running != null) rhythm?.follow(running, position, store.wpm)
        else rhythm?.preview(store.preview(), store.wpm, text.isBlank())
        if (message != null) status?.text = message else if (!busy) status?.text = store.summary()
    }

    private fun paste() {
        val clip = getSystemService(ClipboardManager::class.java).primaryClip
        val text = clip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString()
        if (text.isNullOrEmpty()) { refresh("Nothing to paste. Copy some text first."); return }
        store.text = text
        refresh()
    }

    private fun openApp() = startActivity(
        Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK),
    )

    private fun switchAway() {
        if (Build.VERSION.SDK_INT >= 28 && switchToPreviousInputMethod()) return
        getSystemService(InputMethodManager::class.java).showInputMethodPicker()
    }
}
