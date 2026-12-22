package com.netrunnerxd.humantyper

import android.content.Context
import android.content.SharedPreferences

/** The text to type and all settings. The app and the keyboard share it. */
class Store(context: Context) {
    val p: SharedPreferences = context.getSharedPreferences("humantyper", Context.MODE_PRIVATE)

    var text: String
        get() = p.getString("text", "")!!
        set(v) = p.edit().putString("text", v).apply()
    var wpm: Int
        get() = p.getInt("wpm", 60).coerceIn(MIN_WPM, MAX_WPM)
        set(v) = p.edit().putInt("wpm", v.coerceIn(MIN_WPM, MAX_WPM)).apply()
    var step by int("step", 10)
    var unevenness by int("unevenness", 60)
    var drift by int("drift", 15)
    /** Tenths of a percent. */
    var typos by int("typos", 15)
    var countdown by int("countdown", 0)
    var thinking: Boolean
        get() = p.getBoolean("thinking", true)
        set(v) = p.edit().putBoolean("thinking", v).apply()

    val options get() = TypingOptions(unevenness / 100.0, drift / 100.0, typos / 1000.0, thinking)

    /** The start of a typical run. The fixed seed keeps the pattern still while settings change. */
    fun preview(): TypingPlan =
        TypingPlanner.build(text.take(600).ifBlank { SAMPLE.repeat(4) }, options, seed = 4)

    /** "152 characters, about 30s to type" */
    fun summary(): String {
        val n = TypingPlanner.splitUnits(TypingPlanner.normalize(text)).size
        return if (n == 0) "No text yet" else
            "%,d %s, about %s to type".format(n, if (n == 1) "character" else "characters", duration(n * TypingPlan.baseMs(wpm)))
    }

    private fun int(key: String, default: Int) = object : kotlin.properties.ReadWriteProperty<Store, Int> {
        override fun getValue(thisRef: Store, property: kotlin.reflect.KProperty<*>) = p.getInt(key, default)
        override fun setValue(thisRef: Store, property: kotlin.reflect.KProperty<*>, value: Int) = p.edit().putInt(key, value).apply()
    }

    companion object {
        const val MIN_WPM = 10
        const val MAX_WPM = 1500
        const val SLIDER_MAX = 250
        private const val SAMPLE =
            "This is how your typing will sound, with a pause here, and the odd mistake put right. "

        fun duration(ms: Double): String {
            val s = (ms / 1000).toLong()
            return when {
                s >= 3600 -> "${s / 3600}h ${s % 3600 / 60}m"
                s >= 60 -> "${s / 60}m ${s % 60}s"
                else -> "${s}s"
            }
        }
    }
}
