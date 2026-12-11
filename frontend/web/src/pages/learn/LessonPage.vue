<script setup lang="ts">
/**
 * Learning a course: the outline beside the current lesson. Enrolment decides what is open (D4); locked lessons
 * say why and when they open. Readings are server-rendered and sanitised. Progress is saved on the server; completing
 * a lesson can unlock the next one. Video playback (step 4) is still a placeholder.
 */
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink, useRouter } from 'vue-router'

import { daysLeft, useEnrolmentOutline, useLessonItem } from '@/api/learning'
import FormAlert from '@/components/FormAlert.vue'
import BaseBadge from '@/components/ui/BaseBadge.vue'
import BaseBreadcrumbs from '@/components/ui/BaseBreadcrumbs.vue'
import BaseButton from '@/components/ui/BaseButton.vue'
import BaseDialog from '@/components/ui/BaseDialog.vue'
import ErrorState from '@/components/ui/ErrorState.vue'
import ProgressBar from '@/components/ui/ProgressBar.vue'
import SkeletonBlock from '@/components/ui/SkeletonBlock.vue'
import { useProgress } from '@/composables/useProgress'
import { useMediaQuery } from '@/composables/useMediaQuery'

import CompletionCelebration from './CompletionCelebration.vue'
import LessonNotes from './LessonNotes.vue'
import LessonOutline from './LessonOutline.vue'

const props = defineProps<{ enrolmentId: string; itemId?: string }>()

const { t, locale } = useI18n()
const router = useRouter()
const query = useEnrolmentOutline(() => props.enrolmentId)
const progress = useProgress(() => props.enrolmentId)

const outline = computed(() => query.data.value)
const enrolment = computed(() => outline.value?.enrolment)
const items = computed(() => (outline.value?.modules ?? []).flatMap((m) => m.items))

/** The lesson in the URL, or else the first open lesson not yet done. */
const current = computed(() => {
  const list = items.value
  if (props.itemId) return list.find((i) => i.id === props.itemId) ?? null
  return list.find((i) => i.access !== 'Locked' && !progress.isDone(i.id)) ?? list[0] ?? null
})
const index = computed(() => (current.value ? items.value.indexOf(current.value) : -1))
const previous = computed(() => (index.value > 0 ? items.value[index.value - 1] : undefined))
const next = computed(() => (index.value >= 0 ? items.value[index.value + 1] : undefined))
const module = computed(() =>
  outline.value?.modules.find((m) => m.items.some((i) => i.id === current.value?.id)),
)

const lesson = useLessonItem(
  () => props.enrolmentId,
  () => (current.value && current.value.access !== 'Locked' ? current.value.id : null),
)

const done = computed(() => progress.count(items.value.map((i) => i.id)))
const left = computed(() => daysLeft(enrolment.value?.trialEndsAt))

// Keep the URL on the lesson being shown, so refresh and sharing land in the same place.
watch(current, (item) => {
  if (item && !props.itemId) {
    void router.replace({ name: 'lesson', params: { enrolmentId: props.enrolmentId, itemId: item.id } })
  }
})

function formatDate(value: string | null | undefined): string {
  return value ? new Intl.DateTimeFormat(locale.value, { dateStyle: 'medium' }).format(new Date(value)) : ''
}

/** Phones keep the outline in a drawer; choosing a lesson closes it. */
const outlineOpen = ref(false)
watch(
  () => props.itemId,
  () => (outlineOpen.value = false),
)

/**
 * On phones the actions bar is moved to <body>: the lesson card's backdrop blur would otherwise become the bar's
 * containing block and pin it to the card instead of the screen. 64rem is Tailwind's lg breakpoint.
 */
const wide = useMediaQuery('(min-width: 64rem)')

const celebrate = ref<'lesson' | 'course' | null>(null)

const saving = ref(false)
const saveFailed = ref(false)

async function markDone(): Promise<void> {
  if (!current.value || saving.value) return
  saving.value = true
  saveFailed.value = false
  const finishesCourse = done.value + 1 >= items.value.length
  const ok = await progress.markDone(current.value.id)
  saving.value = false
  if (!ok) {
    saveFailed.value = true
    return
  }
  celebrate.value = finishesCourse ? 'course' : 'lesson'
  if (next.value) {
    await router.push({ name: 'lesson', params: { enrolmentId: props.enrolmentId, itemId: next.value.id } })
  }
}
</script>

<template>
  <div class="flex flex-col gap-4 pb-20 lg:pb-0">
    <BaseBreadcrumbs
      :items="[
        { label: t('pages.myLearning.heading'), to: { name: 'my-learning' } },
        { label: enrolment?.courseTitle ?? t('common.loading') },
      ]"
    />

    <ErrorState
      v-if="query.isError.value"
      :title="t('errors.enrolment.not_found')"
      @retry="query.refetch()"
    />
    <SkeletonBlock v-else-if="!outline || !enrolment" class="h-[32rem]" />

    <template v-else>
      <header class="flex flex-col gap-3">
        <div class="flex flex-wrap items-center gap-3">
          <h1 class="text-2xl font-semibold text-text">{{ enrolment.courseTitle }}</h1>
          <BaseBadge v-if="enrolment.hasAccess" :tone="left <= 2 ? 'warm' : 'accent'">
            {{ t('pages.myLearning.daysLeft', left) }}
          </BaseBadge>
          <BaseBadge v-else>{{ t('pages.myLearning.ended') }}</BaseBadge>
        </div>
        <ProgressBar
          :value="done"
          :max="Math.max(items.length, 1)"
          :label="t('pages.myLearning.progress', { done, total: items.length })"
          :tone="done === items.length && items.length > 0 ? 'success' : 'primary'"
        />
        <FormAlert v-if="!enrolment.hasAccess" tone="info">{{ t('pages.lesson.accessEnded') }}</FormAlert>
      </header>

      <button
        type="button"
        class="glass flex min-h-12 items-center gap-3 rounded-2xl px-4 text-start font-semibold lg:hidden"
        :aria-expanded="outlineOpen"
        @click="outlineOpen = true"
      >
        <svg viewBox="0 0 20 20" fill="currentColor" class="size-5 text-primary" aria-hidden="true">
          <path
            fill-rule="evenodd"
            d="M2 4.75A.75.75 0 0 1 2.75 4h14.5a.75.75 0 0 1 0 1.5H2.75A.75.75 0 0 1 2 4.75Zm0 5A.75.75 0 0 1 2.75 9h14.5a.75.75 0 0 1 0 1.5H2.75A.75.75 0 0 1 2 9.75Zm0 5a.75.75 0 0 1 .75-.75h14.5a.75.75 0 0 1 0 1.5H2.75a.75.75 0 0 1-.75-.75Z"
            clip-rule="evenodd"
          />
        </svg>
        <span class="me-auto">{{ t('pages.lesson.outline') }}</span>
        <span class="text-sm font-normal text-muted">{{
          t('pages.lesson.position', { n: index + 1, total: items.length })
        }}</span>
      </button>

      <BaseDialog v-model:open="outlineOpen" :title="t('pages.lesson.outline')" variant="drawer">
        <LessonOutline :outline="outline" :current-id="current?.id ?? null" :is-done="progress.isDone" />
      </BaseDialog>

      <div class="grid gap-6 lg:grid-cols-[18rem_1fr]">
        <aside
          class="glass hidden rounded-2xl p-3 lg:sticky lg:top-20 lg:block lg:max-h-[calc(100vh-6rem)] lg:self-start lg:overflow-y-auto"
        >
          <LessonOutline :outline="outline" :current-id="current?.id ?? null" :is-done="progress.isDone" />
        </aside>

        <article
          v-if="current"
          class="glass flex flex-col gap-5 rounded-2xl p-5 sm:p-6"
          :aria-labelledby="`lesson-${current.id}`"
        >
          <header class="flex flex-col gap-2">
            <p class="text-sm text-muted">
              <template v-if="module">
                {{ t('pages.lesson.weekHeading', { week: Number(module.week), title: module.title }) }} ·
              </template>
              {{ t(`pages.admin.itemTypes.${current.type}`) }} ·
              {{ t('pages.admin.builder.minutes', Number(current.estimatedMinutes)) }}
            </p>
            <h2 :id="`lesson-${current.id}`" class="text-2xl font-semibold text-text">{{ current.title }}</h2>
            <p v-if="current.dueAt" class="text-sm text-muted">
              {{ t('pages.lesson.suggestedBy', { date: formatDate(current.dueAt) }) }}
            </p>
          </header>

          <div
            v-if="current.access === 'Locked'"
            class="flex flex-col items-center gap-3 rounded-lg border border-dashed border-border px-6 py-12 text-center"
          >
            <svg viewBox="0 0 20 20" fill="currentColor" class="size-10 text-muted" aria-hidden="true">
              <path
                fill-rule="evenodd"
                d="M10 1a4.5 4.5 0 0 0-4.5 4.5V9H5a2 2 0 0 0-2 2v6a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-6a2 2 0 0 0-2-2h-.5V5.5A4.5 4.5 0 0 0 10 1Zm3 8V5.5a3 3 0 1 0-6 0V9h6Z"
                clip-rule="evenodd"
              />
            </svg>
            <p class="text-lg font-semibold">{{ t('pages.lesson.locked') }}</p>
            <p class="text-muted">
              {{ t(`pages.lesson.lockReasons.${current.lockReason}`, { date: formatDate(current.opensAt) }) }}
            </p>
          </div>

          <SkeletonBlock v-else-if="lesson.isPending.value" class="h-64" />
          <ErrorState v-else-if="lesson.isError.value" @retry="lesson.refetch()" />

          <template v-else-if="lesson.data.value">
            <!-- Rendered by the server with raw HTML disabled and the output sanitised. -->
            <!-- eslint-disable vue/no-v-html -->
            <div
              v-if="current.type === 'Reading'"
              class="prose max-w-none"
              v-html="lesson.data.value.bodyHtml ?? ''"
            />
            <!-- eslint-enable vue/no-v-html -->

            <div
              v-else-if="current.type === 'Video'"
              class="relative grid aspect-video place-items-center overflow-hidden rounded-lg bg-slate-900 text-white"
            >
              <div class="flex flex-col items-center gap-3 px-6 text-center">
                <span class="grid size-16 place-items-center rounded-full bg-white/15" aria-hidden="true">
                  <svg viewBox="0 0 20 20" fill="currentColor" class="ms-1 size-8">
                    <path
                      d="M6.3 2.84A1.5 1.5 0 0 0 4 4.11v11.78a1.5 1.5 0 0 0 2.3 1.27l9.34-5.89a1.5 1.5 0 0 0 0-2.54L6.3 2.84Z"
                    />
                  </svg>
                </span>
                <p class="font-semibold">{{ current.title }}</p>
                <p class="max-w-sm text-sm text-white/80">{{ t('pages.lesson.videoSoon') }}</p>
              </div>
            </div>

            <div
              v-else
              class="rounded-lg border border-dashed border-border px-6 py-10 text-center text-muted"
            >
              {{ t('pages.lesson.activitySoon', { type: t(`pages.admin.itemTypes.${current.type}`) }) }}
            </div>
          </template>

          <!-- On phones the lesson actions ride in a bar above the tab bar, so they're always within thumb reach. -->
          <Teleport to="body" :disabled="wide">
            <footer
              class="glass-strong above-tabbar fixed inset-x-0 z-20 flex items-center gap-2 rounded-t-2xl px-3 py-1.5 whitespace-nowrap lg:static lg:z-auto lg:flex-wrap lg:gap-3 lg:rounded-none lg:border-0 lg:border-t lg:border-border lg:bg-transparent lg:px-0 lg:pt-5 lg:pb-0 lg:shadow-none lg:backdrop-blur-none"
            >
              <RouterLink
                v-if="previous"
                :to="{ name: 'lesson', params: { enrolmentId, itemId: previous.id } }"
                class="inline-flex min-h-11 items-center rounded-md px-2 text-primary underline lg:px-3"
              >
                <svg
                  aria-hidden="true"
                  viewBox="0 0 20 20"
                  fill="currentColor"
                  class="me-1 size-4 rtl:rotate-180"
                >
                  <path
                    d="M12.7 4.3a1 1 0 0 1 0 1.4L8.4 10l4.3 4.3a1 1 0 0 1-1.4 1.4l-5-5a1 1 0 0 1 0-1.4l5-5a1 1 0 0 1 1.4 0Z"
                  />
                </svg>
                {{ wide ? t('pages.lesson.previous') : t('pages.lesson.previousShort') }}
              </RouterLink>
              <span class="me-auto" />
              <p
                v-if="progress.isDone(current.id)"
                class="flex items-center gap-2 font-semibold text-success"
                role="status"
              >
                {{ t('pages.lesson.done') }}
              </p>
              <BaseButton
                v-else-if="current.access !== 'Locked' && enrolment.hasAccess"
                :loading="saving"
                @click="markDone"
              >
                {{
                  next
                    ? wide
                      ? t('pages.lesson.markDoneNext')
                      : t('pages.lesson.markDoneNextShort')
                    : t('pages.lesson.markDone')
                }}
              </BaseButton>
              <RouterLink
                v-if="next && (progress.isDone(current.id) || current.access === 'Locked')"
                :to="{ name: 'lesson', params: { enrolmentId, itemId: next.id } }"
                class="inline-flex min-h-11 items-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
              >
                {{ t('pages.lesson.next') }}
              </RouterLink>
            </footer>
          </Teleport>
          <FormAlert v-if="saveFailed" role="alert">{{ t('pages.lesson.saveFailed') }}</FormAlert>
          <LessonNotes
            v-if="current.access !== 'Locked' && lesson.data.value"
            :enrolment-id="enrolmentId"
            :item-id="current.id"
          />
        </article>
      </div>
    </template>

    <CompletionCelebration v-model="celebrate" />
  </div>
</template>
