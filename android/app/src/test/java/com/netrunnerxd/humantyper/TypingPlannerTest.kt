package com.netrunnerxd.humantyper

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class TypingPlannerTest {
    private val text = "Hello there! Visit https://example.com today, it's 42 🙂 café.\n\tSecond line of plain words here."

    private fun replay(plan: TypingPlan): String {
        val out = ArrayList<String>()
        plan.keys.forEach { if (it.backspace) out.removeAt(out.size - 1) else out.add(it.text) }
        return out.joinToString("")
    }

    @Test fun everyPlanEndsWithExactlyTheText() {
        for (typos in listOf(0.0, 0.015, 0.5)) for (seed in 0 until 300)
            assertEquals(text, replay(TypingPlanner.build(text, TypingOptions(typoRate = typos), seed)))
    }

    @Test fun averagesTheChosenSpeed() {
        val plan = TypingPlanner.build(text, TypingOptions(typoRate = 0.1), 1)
        assertEquals(plan.netChars.toDouble(), plan.total, 1e-6)
    }

    @Test fun marksTheMistakeAndItsBackspaces() {
        val plan = TypingPlanner.build(text, TypingOptions(typoRate = 0.5), 2)
        val backspaces = plan.keys.count { it.backspace }
        assertTrue(backspaces > 0)
        assertEquals(2 * backspaces, plan.isFix.count { it })
    }

    @Test fun noTyposInLinksOrNumbers() {
        val units = TypingPlanner.splitUnits("https://example.com abc123 word")
        assertTrue((0 until 26).none { TypingPlanner.isTypoEligible(units, it) })
        assertTrue(TypingPlanner.isTypoEligible(units, units.size - 1))
    }

    @Test fun emojiIsOneKeyAndEmptyTextIsEmpty() {
        assertEquals(listOf("a", "🙂", "b"), TypingPlanner.splitUnits("a🙂b"))
        assertEquals(0, TypingPlanner.build("", TypingOptions()).keys.size)
    }
}
