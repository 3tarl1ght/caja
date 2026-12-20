package app.caja.mobile

import org.junit.Assert.*
import org.junit.Test
import java.time.LocalDate
import java.time.ZoneId

class PlannerTest {
    private val day = LocalDate.of(2026, 12, 31)
    private val task = Task("a", "验收", "", null, false, null, day.toString(), false, 0, 10, 10)

    @Test fun splitAtMidnightAndResolveOverlaps() {
        val data = Workspace(tasks = listOf(task.copy(slot = TimeSlot(1410, 1470)),
            task.copy(id = "b", slot = TimeSlot(1380, 1440)), task.copy(id = "c", slot = TimeSlot(540, 600))))
        val layout = segments(day, data.onDate(day))
        assertEquals(listOf(1, 2, 2), layout.map { it.lanes })
        assertEquals(listOf(0, 0, 1), layout.map { it.lane })
        val next = day.plusDays(1)
        val block = segments(next, data.onDate(next)).single()
        assertEquals(0, block.start)
        assertEquals(30, block.end)
        assertEquals("a", block.task.id)
    }

    @Test fun snapshotReopensAndOldDataRemainAllDay() {
        val state = Snapshot(workspace = Workspace(tasks = listOf(task.copy(slot = TimeSlot(630, 660)))))
            .saveCountdown("", "验收", 3000, 1000)
        val saved = state.toJson()
        assertEquals(state, readSnapshot(saved))
        saved.remove("slots")
        saved.remove("countdowns")
        val old = readSnapshot(saved)
        assertTrue(old.countdowns.isEmpty())
        assertNull(old.workspace.onDate(day).single().slot)
    }

    @Test fun statsCountDoneByCompletionDateAndExcludeDeleted() {
        val completed = day.atStartOfDay(ZoneId.systemDefault()).toInstant().toEpochMilli()
        val late = task.copy(id = "b", dueDate = day.minusDays(1).toString())
        val done = late.copy(id = "c", done = true, doneAt = completed)
        val tasks = Workspace(tasks = listOf(task, late, done, done.copy(id = "d", deletedAt = completed))).activeTasks
        assertEquals(listOf(task), summaryTasks(tasks, day, "today"))
        assertEquals(listOf(late), summaryTasks(tasks, day, "overdue"))
        assertEquals(listOf(done), summaryTasks(tasks, day, "done"))
        assertTrue(summaryTasks(tasks, day.plusDays(1), "done").isEmpty())
    }

    @Test fun timerBoundariesAndEdit() {
        val state = Snapshot().saveCountdown("", "评审", 3000, 1000)
        val item = state.countdowns.single()
        assertEquals(1L, item.seconds(2999))
        assertEquals(0L, item.seconds(3001))
        assertEquals(0.5, item.elapsed(2000), 0.0)
        assertEquals(1.0, item.elapsed(4000), 0.0)
        val edited = state.saveCountdown(item.id, "会议", 4000, 2000)
        assertEquals(item.created, edited.countdowns.single().created)
        assertThrows(IllegalArgumentException::class.java) { state.saveCountdown("", "已过期", 2000, 3000) }
    }
}
