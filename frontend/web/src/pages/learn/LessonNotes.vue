<script setup lang="ts">
/**
 * The learner's private notes on a lesson (Stage 3 plan D9). The learner writes, edits and deletes them; a guardian
 * sees their child's notes read-only. Text is shown as plain text (Vue escapes it), keeping the learner's line breaks.
 */
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { computed, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'

import { api } from '@/api'
import { useSession } from '@/api/session'
import FormAlert from '@/components/FormAlert.vue'
import BaseButton from '@/components/ui/BaseButton.vue'
import BaseTextarea from '@/components/ui/BaseTextarea.vue'
import { useForm } from '@/composables/useForm'

const props = defineProps<{ enrolmentId: string; itemId: string }>()

const MAX = 2000
const { t, locale } = useI18n()
const queryClient = useQueryClient()
const session = useSession()
const headingId = useId()
const form = useForm()
const editForm = useForm()
const draft = ref('')
const editingId = ref<string | null>(null)
const editText = ref('')

/** Only the learner writes notes; a guardian reads their child's. */
const isGuardian = computed(
  () => session.data.value?.user.kind === 'Holder' && session.data.value.account?.type === 'Guardian',
)

const key = computed(() => ['learning', 'notes', props.enrolmentId, props.itemId] as const)
const notes = useQuery({
  queryKey: key,
  queryFn: async () => {
    const { data, response } = await api.client.GET(
      '/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/notes',
      {
        params: { path: { enrolmentId: props.enrolmentId, itemId: props.itemId } },
      },
    )
    if (!data) throw new Error(`HTTP ${response.status}`)
    return data
  },
})

const path = computed(() => ({ enrolmentId: props.enrolmentId, itemId: props.itemId }))

async function refresh(): Promise<void> {
  await queryClient.invalidateQueries({ queryKey: key.value })
}

async function add(): Promise<void> {
  if (!draft.value.trim()) return form.fail('learning.note_required', 'body')
  const ok = await form.run(() =>
    api.client.POST('/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/notes', {
      params: { path: path.value },
      body: { body: draft.value, positionSeconds: null },
    }),
  )
  if (ok) {
    draft.value = ''
    await refresh()
  }
}

function startEdit(id: string, body: string): void {
  editingId.value = id
  editText.value = body
  editForm.clear()
}

async function saveEdit(noteId: string): Promise<void> {
  if (!editText.value.trim()) return editForm.fail('learning.note_required', 'body')
  const ok = await editForm.run(() =>
    api.client.PUT('/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/notes/{noteId}', {
      params: { path: { ...path.value, noteId } },
      body: { body: editText.value },
    }),
  )
  if (ok) {
    editingId.value = null
    await refresh()
  }
}

async function remove(noteId: string): Promise<void> {
  if (!window.confirm(t('pages.lesson.notes.confirmDelete'))) return
  const ok = await editForm.run(() =>
    api.client.DELETE('/api/v1/learning/enrolments/{enrolmentId}/items/{itemId}/notes/{noteId}', {
      params: { path: { ...path.value, noteId } },
    }),
  )
  if (ok) await refresh()
}

function when(value: string): string {
  return new Intl.DateTimeFormat(locale.value, { dateStyle: 'medium', timeStyle: 'short' }).format(
    new Date(value),
  )
}
</script>

<template>
  <section :aria-labelledby="headingId" class="flex flex-col gap-4 border-t border-border pt-5">
    <div class="flex flex-col gap-1">
      <h2 :id="headingId" class="text-lg font-semibold text-text">{{ t('pages.lesson.notes.heading') }}</h2>
      <p class="text-sm text-muted">
        {{ isGuardian ? t('pages.lesson.notes.guardianHint') : t('pages.lesson.notes.hint') }}
      </p>
    </div>

    <FormAlert v-if="editForm.formError()">{{ editForm.formError() }}</FormAlert>

    <p v-if="notes.isError.value" class="text-sm text-danger">{{ t('pages.lesson.notes.loadFailed') }}</p>
    <p v-else-if="notes.data.value && notes.data.value.length === 0" class="text-sm text-muted">
      {{ isGuardian ? t('pages.lesson.notes.noneGuardian') : t('pages.lesson.notes.none') }}
    </p>
    <ul v-else-if="notes.data.value" class="flex flex-col gap-3">
      <li v-for="note in notes.data.value" :key="note.id" class="rounded-xl bg-surface-muted p-4">
        <form
          v-if="editingId === note.id"
          class="flex flex-col gap-3"
          novalidate
          @submit.prevent="saveEdit(note.id)"
        >
          <BaseTextarea
            :id="`edit-${note.id}`"
            v-model="editText"
            :label="t('pages.lesson.notes.editLabel')"
            :maxlength="MAX"
            :rows="3"
            :errors="editForm.fieldErrors('body')"
          />
          <div class="flex flex-wrap gap-2">
            <BaseButton type="submit" :loading="editForm.pending.value">{{
              t('pages.lesson.notes.save')
            }}</BaseButton>
            <BaseButton variant="ghost" @click="editingId = null">{{
              t('pages.lesson.notes.cancel')
            }}</BaseButton>
          </div>
        </form>
        <template v-else>
          <p class="break-words whitespace-pre-line text-text">{{ note.body }}</p>
          <div class="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1">
            <p class="me-auto text-xs text-muted">{{ when(note.updatedAt) }}</p>
            <template v-if="note.canEdit">
              <BaseButton variant="ghost" @click="startEdit(note.id, note.body)">
                {{ t('pages.lesson.notes.edit') }}
              </BaseButton>
              <BaseButton variant="ghost" @click="remove(note.id)">
                {{ t('pages.lesson.notes.delete') }}
              </BaseButton>
            </template>
          </div>
        </template>
      </li>
    </ul>

    <form v-if="!isGuardian" class="flex flex-col gap-3" novalidate @submit.prevent="add">
      <FormAlert v-if="form.formError()">{{ form.formError() }}</FormAlert>
      <BaseTextarea
        id="new-note"
        v-model="draft"
        :label="t('pages.lesson.notes.newLabel')"
        :maxlength="MAX"
        :rows="3"
        :errors="form.fieldErrors('body')"
      />
      <BaseButton type="submit" variant="secondary" class="self-start" :loading="form.pending.value">
        {{ t('pages.lesson.notes.add') }}
      </BaseButton>
    </form>
  </section>
</template>
