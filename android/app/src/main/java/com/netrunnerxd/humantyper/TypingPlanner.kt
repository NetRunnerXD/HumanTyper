package com.netrunnerxd.humantyper

import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.exp
import kotlin.math.ln
import kotlin.math.max
import kotlin.math.sin
import kotlin.math.sqrt
import kotlin.random.Random

/** One key press. [delay] is the wait before it, in average keystrokes, so speed can change live. */
data class Key(val text: String, val delay: Double, val backspace: Boolean = false)

data class TypingOptions(
    val humanize: Double = 0.6,
    val drift: Double = 0.15,
    val typoRate: Double = 0.015,
    val thinkingPauses: Boolean = true,
)

class TypingPlan(val keys: List<Key>, val netChars: Int) {
    /** Time at which each key is pressed, in average keystrokes. */
    val times = DoubleArray(keys.size).also { t ->
        var sum = 0.0
        keys.forEachIndexed { i, k -> sum += k.delay; t[i] = sum }
    }

    /** True for the keys of a mistake and the backspaces that remove it. */
    val isFix = BooleanArray(keys.size).also { fix ->
        var i = 0
        while (i < keys.size) {
            if (!keys[i].backspace) { i++; continue }
            val start = i
            while (i < keys.size && keys[i].backspace) i++
            for (k in max(0, 2 * start - i) until i) fix[k] = true
        }
    }

    val total: Double get() = times.lastOrNull() ?: 0.0

    companion object {
        /** Average time per keystroke; a word is 5 characters. */
        fun baseMs(wpm: Int) = 60000.0 / (wpm.coerceIn(1, 2000) * 5.0)
    }
}

/**
 * Turns text into key presses with human timing and typos that get corrected.
 * Kotlin port of src/HumanTyper/Core/TypingPlanner.cs; keep the two in step.
 */
object TypingPlanner {
    private val fastPairs = ("th he in er an re on at en nd ti es or te of ed is it al ar st to nt ng se ha as ou " +
        "io le ve co me de hi ri ro ic ne ea ra ce").split(' ').toSet()

    private val neighbors = mapOf(
        'q' to "wa", 'w' to "qeas", 'e' to "wrsd", 'r' to "etdf", 't' to "ryfg", 'y' to "tugh", 'u' to "yihj",
        'i' to "uojk", 'o' to "ipkl", 'p' to "ol", 'a' to "qwsz", 's' to "awedxz", 'd' to "serfcx", 'f' to "drtgvc",
        'g' to "ftyhbv", 'h' to "gyujnb", 'j' to "huikmn", 'k' to "jiolm", 'l' to "kop", 'z' to "asx", 'x' to "zsdc",
        'c' to "xdfv", 'v' to "cfgb", 'b' to "vghn", 'n' to "bhjm", 'm' to "njk",
    )

    fun normalize(text: String) = text.replace("\r\n", "\n").replace('\r', '\n')

    /** Splits into keystrokes; an emoji's surrogate pair is one keystroke. */
    fun splitUnits(s: String): List<String> {
        val out = ArrayList<String>(s.length)
        var i = 0
        while (i < s.length) {
            val n = Character.charCount(s.codePointAt(i))
            out.add(s.substring(i, i + n))
            i += n
        }
        return out
    }

    fun build(text: String, o: TypingOptions, seed: Int? = null): TypingPlan {
        val rng = if (seed == null) Random.Default else Random(seed)
        val units = splitUnits(normalize(text))
        val keys = ArrayList<Key>(units.size + units.size / 16 + 8)
        val h = o.humanize.coerceIn(0.0, 1.0)
        val sigma = 0.06 + 0.34 * h
        val drift = SpeedDrift(rng, o.drift.coerceIn(0.0, 0.6))
        var cooldown = 0

        for (i in units.indices) {
            val speed = drift.next()
            val f = keyFactor(units, i, rng, sigma, h, o.thinkingPauses) / speed
            if (cooldown > 0) {
                cooldown--
            } else if (o.typoRate > 0 && isTypoEligible(units, i) && rng.nextDouble() < o.typoRate) {
                addTypo(units, i, f, speed, sigma, h, rng, keys)
                cooldown = 3 + rng.nextInt(4)
                continue
            }
            keys.add(Key(units[i], f))
        }

        // Scale so the whole run averages exactly the chosen speed, pauses and typos included.
        val sum = keys.sumOf { it.delay }
        val scale = if (sum > 0) units.size / sum else 1.0
        return TypingPlan(keys.map { it.copy(delay = it.delay * scale) }, units.size)
    }

    private fun keyFactor(u: List<String>, i: Int, rng: Random, sigma: Double, h: Double, thinking: Boolean): Double {
        if (i == 0) return 0.6
        val c = u[i][0]
        val p = u[i - 1][0]
        var f = jitter(rng, sigma)

        if ((u[i - 1] + u[i]).lowercase() in fastPairs) f *= 1 - 0.3 * h
        when {
            c.isDigit() -> f *= 1 + 0.25 * h
            c.isUpperCase() -> f *= 1 + 0.2 * h
            c == ' ' -> f *= 1 - 0.1 * h
            !c.isLetter() && !c.isWhitespace() -> f *= 1 + 0.4 * h
        }
        when {
            p == '\n' -> f += h * uniform(rng, 2.5, 7.0)
            p in ".!?" && (c == ' ' || c == '\n') -> f += h * uniform(rng, 1.5, 3.5)
            p in ",;:" && c == ' ' -> f += h * uniform(rng, 0.6, 1.8)
            p == ' ' && c != ' ' -> f += h * uniform(rng, 0.15, 0.8)
        }
        if (thinking && (p == ' ' || p == '\n') && c != ' ' && rng.nextDouble() < 0.02 * h) f += uniform(rng, 5.0, 15.0)
        return f
    }

    /** A wrong, doubled or swapped letter, maybe a few more letters, a pause, backspaces, then the right letter. */
    private fun addTypo(
        u: List<String>, i: Int, first: Double, speed: Double, sigma: Double, h: Double, rng: Random, keys: MutableList<Key>,
    ) {
        val wrong = ArrayList<String>(5)
        val roll = rng.nextDouble()
        val canSwap = i + 1 < u.size && isAsciiLetter(u[i + 1]) && !u[i + 1].equals(u[i], ignoreCase = true)
        val near = neighbors[u[i][0].lowercaseChar()]
        var next = i + 1
        if (roll < 0.2 && canSwap) {
            wrong += u[i + 1]; wrong += u[i]; next = i + 2
        } else if (roll < 0.4 || near == null) {
            wrong += u[i]; wrong += u[i]
        } else {
            val n = near[rng.nextInt(near.length)]
            wrong += (if (u[i][0].isUpperCase()) n.uppercaseChar() else n).toString()
        }

        var extra = rng.nextInt(3)
        while (next < u.size && extra > 0 && isAsciiLetter(u[next])) { wrong += u[next]; next++; extra-- }

        wrong.forEachIndexed { k, w -> keys += Key(w, if (k == 0) first else jitter(rng, sigma) / speed) }
        for (k in wrong.indices) {
            val f = if (k == 0) uniform(rng, 1.5, 4.0) * (0.5 + h) else 0.45 * jitter(rng, sigma * 0.5)
            keys += Key("", f, backspace = true)
        }
        keys += Key(u[i], uniform(rng, 0.8, 1.5) / speed)
    }

    /** Typos only go on letters inside plain words, never in numbers, links or code. */
    fun isTypoEligible(u: List<String>, i: Int): Boolean {
        if (!isAsciiLetter(u[i])) return false
        var start = i
        var end = i
        while (start > 0 && !u[start - 1][0].isWhitespace()) start--
        while (end < u.size - 1 && !u[end + 1][0].isWhitespace()) end++
        while (start <= end && u[start][0] in "\"'([{") start++
        while (end >= start && u[end][0] in ".,;:!?)]}\"'") end--
        if (end - start + 1 < 2 || i < start || i > end) return false
        return (start..end).all { isAsciiLetter(u[it]) || u[it] == "-" || u[it] == "'" }
    }

    private fun isAsciiLetter(s: String) = s.length == 1 && (s[0] in 'a'..'z' || s[0] in 'A'..'Z')
    private fun uniform(rng: Random, a: Double, b: Double) = a + rng.nextDouble() * (b - a)
    private fun jitter(rng: Random, sigma: Double) = exp(-sigma * sigma / 2 + sigma * gaussian(rng))
    private fun gaussian(rng: Random) = sqrt(-2 * ln(1 - rng.nextDouble())) * cos(2 * PI * rng.nextDouble())

    /** Slow wave plus random walk, so the speed wanders over a long text. */
    private class SpeedDrift(private val rng: Random, private val amp: Double) {
        private var angle = rng.nextDouble() * 2 * PI
        private var period = 120 + rng.nextInt(220)
        private var walk = 0.0

        fun next(): Double {
            if (amp <= 0) return 1.0
            angle += 2 * PI / period
            if (rng.nextDouble() < 0.004) period = 120 + rng.nextInt(220)
            walk = (walk * 0.98 + gaussian(rng) * 0.12).coerceIn(-1.0, 1.0)
            return max(0.25, 1 + amp * (0.65 * sin(angle) + 0.35 * walk))
        }
    }
}
