package com.netrunnerxd.humantyper

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Typeface
import android.graphics.drawable.ClipDrawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.LayerDrawable
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.Button
import android.widget.LinearLayout
import android.widget.SeekBar
import android.widget.TextView
import kotlin.math.max

/** Same palette as the Windows app: enamel body, dark keys, white paper, red for mistakes and Stop. */
object Palette {
    val enamel = Color.parseColor("#A9C5BF")
    val enamelEdge = Color.parseColor("#7D9F98")
    val enamelLight = Color.parseColor("#C3D8D3")
    val ink = Color.parseColor("#14262A")
    val inkSoft = Color.parseColor("#2F474A")
    val key = Color.parseColor("#22393E")
    val keyLip = Color.parseColor("#0B1719")
    val legend = Color.parseColor("#EEF4F2")
    val paper = Color.parseColor("#FAFCFC")
    val paperHint = Color.parseColor("#5F7276")
    val red = Color.parseColor("#B3261E")
    val redLip = Color.parseColor("#6E130E")
    val markAhead = Color.parseColor("#7E9995")
    val fix = Color.parseColor("#FF6A5E")
    val fixAhead = Color.parseColor("#C4493F")

    val label: Typeface = Typeface.create("sans-serif-condensed-medium", Typeface.NORMAL)
    val strong: Typeface = Typeface.create("sans-serif-condensed", Typeface.BOLD)
}

fun Context.dp(v: Number): Int = (v.toFloat() * resources.displayMetrics.density + 0.5f).toInt()

fun Context.label(text: String, size: Float = 16f, color: Int = Palette.ink, face: Typeface = Palette.label) =
    TextView(this).apply {
        this.text = text
        textSize = size
        setTextColor(color)
        typeface = face
    }

fun row(context: Context, vararg views: View) = LinearLayout(context).apply {
    gravity = Gravity.CENTER_VERTICAL
    views.forEach { addView(it) }
}

fun lp(w: Int = MATCH_PARENT, h: Int = WRAP_CONTENT, weight: Float = 0f, top: Int = 0, start: Int = 0) =
    LinearLayout.LayoutParams(w, h, weight).apply { topMargin = top; marginStart = start }

/** A key with a lip under it that sinks when pressed. */
@SuppressLint("ViewConstructor")
class KeyButton(context: Context, text: String, private val face: Int, private val lip: Int) : Button(context) {
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val depth = context.dp(4).toFloat()

    init {
        this.text = text
        background = null
        stateListAnimator = null
        isAllCaps = false
        textSize = 18f
        typeface = Palette.label
        setTextColor(Palette.legend)
        minHeight = context.dp(56)
        setPadding(context.dp(12), 0, context.dp(12), depth.toInt())
    }

    override fun drawableStateChanged() {
        super.drawableStateChanged()
        alpha = if (isEnabled) 1f else 0.45f
        invalidate()
    }

    override fun onDraw(canvas: Canvas) {
        val r = context.dp(8).toFloat()
        val sink = if (isPressed) depth - context.dp(1) else 0f
        paint.color = lip
        canvas.drawRoundRect(0f, depth, width.toFloat(), height.toFloat(), r, r, paint)
        paint.color = face
        canvas.drawRoundRect(0f, sink, width.toFloat(), height - depth + sink, r, r, paint)
        if (isFocused) {
            paint.color = Palette.legend
            paint.style = Paint.Style.STROKE
            paint.strokeWidth = context.dp(2).toFloat()
            val i = context.dp(4).toFloat()
            canvas.drawRoundRect(i, i + sink, width - i, height - depth - i + sink, r, r, paint)
            paint.style = Paint.Style.FILL
        }
        canvas.save()
        canvas.translate(0f, sink)
        super.onDraw(canvas)
        canvas.restore()
    }
}

/** A quiet button that sits flat on the body. */
fun Context.flatButton(text: String, description: String? = null, onClick: () -> Unit) = Button(this).apply {
    this.text = text
    contentDescription = description
    isAllCaps = false
    textSize = 15f
    typeface = Palette.label
    setTextColor(Palette.ink)
    stateListAnimator = null
    minWidth = dp(48); minimumWidth = dp(48)
    minHeight = dp(48); minimumHeight = dp(48)
    val shape = GradientDrawable().apply { cornerRadius = dp(6).toFloat(); setColor(Palette.enamelLight) }
    background = android.graphics.drawable.RippleDrawable(
        android.content.res.ColorStateList.valueOf(Palette.enamelEdge),
        android.graphics.drawable.InsetDrawable(shape, 0, dp(4), 0, dp(4)), null,
    )
    setPadding(dp(14), 0, dp(14), 0) // after the background, which resets it
    setOnClickListener { onClick() }
}

/** A ruled line with a small key riding on it. */
fun Context.slider(name: String, min: Int, max: Int, value: Int, onChange: (Int) -> Unit) = SeekBar(this).apply {
    contentDescription = name
    this.min = min
    this.max = max
    progress = value
    splitTrack = false
    minimumHeight = dp(48)
    fun line(c: Int) = GradientDrawable().apply { setColor(c); setSize(0, dp(3)) }
    progressDrawable = LayerDrawable(
        arrayOf(line(Palette.enamelEdge), ClipDrawable(line(Palette.ink), Gravity.START, ClipDrawable.HORIZONTAL)),
    ).apply {
        setId(0, android.R.id.background)
        setId(1, android.R.id.progress)
        for (i in 0..1) { setLayerHeight(i, dp(3)); setLayerGravity(i, Gravity.CENTER_VERTICAL or Gravity.FILL_HORIZONTAL) }
    }
    val body = GradientDrawable().apply { setColor(Palette.key); cornerRadius = dp(4).toFloat(); setSize(dp(18), dp(28)) }
    val notch = GradientDrawable().apply { setColor(Palette.legend) }
    thumb = LayerDrawable(arrayOf(body, notch)).apply { setLayerInset(1, dp(8), dp(7), dp(8), dp(7)) }
    thumbOffset = dp(9)
    setPadding(dp(9), 0, dp(9), 0)
    setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
        override fun onProgressChanged(s: SeekBar, v: Int, fromUser: Boolean) { if (fromUser) onChange(v) }
        override fun onStartTrackingTouch(s: SeekBar) {}
        override fun onStopTrackingTouch(s: SeekBar) {}
    })
}

/** Repeats [action] while the finger stays down. */
@SuppressLint("ClickableViewAccessibility")
fun View.repeatWhileHeld(action: () -> Unit) {
    val again = object : Runnable { override fun run() { action(); postDelayed(this, 90) } }
    setOnTouchListener { v, e ->
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN -> v.postDelayed(again, 450)
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> v.removeCallbacks(again)
        }
        false
    }
}

/** Speed number, minus, slider, plus. Shared by the app and the keyboard. */
@SuppressLint("ViewConstructor")
class SpeedRow(context: Context, private val store: Store, private val onChange: () -> Unit) : LinearLayout(context) {
    val number = context.label("", 36f, face = Palette.strong)
    private val bar = context.slider("Speed", Store.MIN_WPM, Store.SLIDER_MAX, 60) { set(it, fromSlider = true) }

    init {
        gravity = Gravity.CENTER_VERTICAL
        number.gravity = Gravity.CENTER_VERTICAL
        number.minHeight = context.dp(48)
        addView(number, lp(WRAP_CONTENT))
        addView(context.label("words per\nminute", 13f), lp(WRAP_CONTENT, start = context.dp(8)))
        addView(step("\u2212", "Slower", -1), lp(context.dp(48), start = context.dp(10)))
        addView(bar, lp(0, weight = 1f))
        addView(step("+", "Faster", 1), lp(context.dp(48)))
        refresh()
    }

    private fun step(sign: String, name: String, direction: Int) =
        context.flatButton(sign, name) { set(store.wpm + direction * store.step) }.apply {
            textSize = 20f
            setPadding(0, 0, 0, 0)
            repeatWhileHeld { set(store.wpm + direction * store.step) }
        }

    fun set(wpm: Int, fromSlider: Boolean = false) {
        store.wpm = wpm
        refresh(fromSlider)
        onChange()
    }

    /** The slider covers 10 to 250 and stretches when the speed is higher. */
    fun refresh(fromSlider: Boolean = false) {
        val wpm = store.wpm
        number.text = wpm.toString()
        number.contentDescription = "$wpm words per minute"
        if (!fromSlider) {
            bar.max = max(Store.SLIDER_MAX, (wpm + 49) / 50 * 50)
            bar.progress = wpm
        }
    }
}

/**
 * Every planned key press over time: a mark per key, gaps where the typing pauses,
 * red where a typo is made and fixed. Scrolls past a playhead while typing.
 */
class RhythmView(context: Context) : View(context) {
    private val paint = Paint()
    private var plan: TypingPlan? = null
    private var position = 0.0
    private var running = false
    private var sample = false
    private var wpm = 60

    init { contentDescription = "Typing rhythm: gaps are pauses, red marks are typos being fixed" }

    fun preview(plan: TypingPlan, wpm: Int, sample: Boolean) = show(plan, 0.0, wpm, false, sample)
    fun follow(plan: TypingPlan, position: Double, wpm: Int) = show(plan, position, wpm, true, false)

    private fun show(plan: TypingPlan, position: Double, wpm: Int, running: Boolean, sample: Boolean) {
        this.plan = plan; this.position = position; this.wpm = wpm; this.running = running; this.sample = sample
        invalidate()
    }

    override fun onDraw(c: Canvas) {
        val d = resources.displayMetrics.density
        val w = width.toFloat()
        val h = height.toFloat()
        c.drawColor(Palette.ink)
        val plan = plan ?: return
        val scale = (TypingPlan.baseMs(wpm) * 0.035).coerceIn(1.6, 26.0) * d
        val origin = if (running) w * 0.35f else 10 * d
        val mark = if (scale < 3 * d) d else 2 * d
        val base = h - 9 * d

        var i = plan.times.binarySearch(position - origin / scale)
        if (i < 0) i = -i - 1
        while (i < plan.times.size) {
            val x = origin + ((plan.times[i] - position) * scale).toFloat()
            if (x > w) break
            val key = plan.keys[i]
            val tall = when (key.text) { "\n" -> 1f; " " -> 0.18f; else -> 0.68f } * (base - 5 * d)
            val done = if (running) plan.times[i] <= position else !sample
            paint.color = when {
                plan.isFix[i] -> if (done) Palette.fix else Palette.fixAhead
                else -> if (done) Palette.legend else Palette.markAhead
            }
            c.drawRect(x, base - tall, x + mark, base, paint)
            i++
        }
        if (running) {
            paint.color = Palette.legend
            c.drawRect(origin, 0f, origin + d, h, paint)
            c.drawRect(0f, h - 3 * d, (w * position / max(plan.total, 0.001)).toFloat(), h, paint)
        }
    }
}
