import { useQueryClient } from '@tanstack/vue-query'
import { computed, toValue, type MaybeRefOrGetter } from 'vue'

import { api } from '@/api'
import { learningKeys, useEnrolmentOutline } from '@/api/learning'

/**
 * A learner's progress on one enrolment, saved on the server (Learning module). Which lessons are done comes from the
 * enrolment outline; marking one done tells the server, then refreshes the outline (the next lesson may unlock) and
 * the enrolment list (lesson counts).
 */
export function useProgress(enrolmentId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient()
  const outline = useEnrolmentOutline(enrolmentId)

  const done = computed(
    () =>
      new Set(
        (outline.data.value?.modules ?? []).flatMap((m) =>
          m.items.filter((i) => i.completed).map((i) => i.id),
        ),
      ),
  )

  function isDone(itemId: string): boolean {
    return done.value.has(itemId)
  }

  function count(itemIds: readonly string[]): number {
    return itemIds.filter((i) => done.value.has(i)).length
  }

  /** Returns false if the server refused (for example the lesson is locked), so the page can stay put. */
  async function markDone(itemId: string): Promise<boolean> {
    const id = toValue(enrolmentId)
    if (isDone(itemId)) return true
    const { response } = await api.client.POST(
      '/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/complete',
      {
        params: { path: { enrolmentId: id, itemId } },
      },
    )
    if (!response.ok) return false
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: learningKeys.outline(id) }),
      queryClient.invalidateQueries({ queryKey: learningKeys.enrolments }),
    ])
    return true
  }

  return { isDone, count, markDone }
}
