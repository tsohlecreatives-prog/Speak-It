<script setup lang="ts">
/** "Continue where you left off": the most recent course with access, its next lesson and progress, one tap away. */
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import { useEnrolmentOutline, type Enrolment } from '@/api/learning'
import ProgressRing from '@/components/ui/ProgressRing.vue'
import SkeletonBlock from '@/components/ui/SkeletonBlock.vue'
import { useProgress } from '@/composables/useProgress'

import { nextLesson } from './learner'

const props = defineProps<{ enrolment: Enrolment; learnerName?: string }>()

const { t } = useI18n()
const outline = useEnrolmentOutline(() => props.enrolment.id)
const progress = useProgress(() => props.enrolment.id)

const modules = computed(() => outline.data.value?.modules ?? [])
const total = computed(() => modules.value.reduce((n, m) => n + m.items.length, 0))
const done = computed(() => progress.count(modules.value.flatMap((m) => m.items.map((i) => i.id))))
const percent = computed(() => (total.value ? Math.round((done.value / total.value) * 100) : 0))
const next = computed(() => nextLesson(modules.value, progress.isDone))
const finished = computed(() => total.value > 0 && done.value === total.value)
</script>

<template>
  <section
    aria-labelledby="continue-heading"
    class="glass glow-hover relative overflow-hidden rounded-3xl p-6 sm:p-8"
  >
    <!-- A soft wash of the brand colours behind the content; decorative only. -->
    <div
      class="pointer-events-none absolute -end-16 -top-20 size-64 rounded-full bg-primary/20 blur-3xl"
      aria-hidden="true"
    />
    <SkeletonBlock v-if="!outline.data.value" class="h-32" />
    <div v-else class="relative flex flex-col gap-6 sm:flex-row sm:items-center">
      <ProgressRing
        :value="percent"
        :label="t('pages.dashboard.continue.progress')"
        :size="96"
        class="shrink-0"
      />
      <div class="flex min-w-0 flex-1 flex-col gap-1">
        <h2 id="continue-heading" class="text-sm font-semibold tracking-wide text-primary uppercase">
          {{
            finished ? t('pages.dashboard.continue.finishedHeading') : t('pages.dashboard.continue.heading')
          }}
        </h2>
        <p v-if="learnerName" class="text-sm text-muted">
          {{ t('pages.myLearning.forLearner', { name: learnerName }) }}
        </p>
        <p class="text-2xl font-semibold text-text">{{ enrolment.courseTitle }}</p>
        <p v-if="next" class="text-muted">
          {{ t('pages.dashboard.continue.next', { title: next.title }) }}
        </p>
        <p v-else-if="finished" class="text-muted">{{ t('pages.dashboard.continue.finished') }}</p>
      </div>
      <RouterLink
        :to="{ name: 'lesson', params: { enrolmentId: enrolment.id, itemId: next?.id } }"
        class="inline-flex min-h-12 items-center justify-center gap-2 rounded-xl bg-primary px-6 text-lg font-semibold text-on-primary shadow-glow-primary transition-transform hover:-translate-y-0.5 motion-reduce:transform-none"
      >
        {{
          finished
            ? t('pages.myLearning.review')
            : done > 0
              ? t('pages.myLearning.continue')
              : t('pages.myLearning.start')
        }}
        <svg viewBox="0 0 20 20" fill="currentColor" class="size-5 rtl:-scale-x-100" aria-hidden="true">
          <path
            fill-rule="evenodd"
            d="M3 10a.75.75 0 0 1 .75-.75h10.64l-3.22-3.22a.75.75 0 1 1 1.06-1.06l4.5 4.5a.75.75 0 0 1 0 1.06l-4.5 4.5a.75.75 0 1 1-1.06-1.06l3.22-3.22H3.75A.75.75 0 0 1 3 10Z"
            clip-rule="evenodd"
          />
        </svg>
      </RouterLink>
    </div>
  </section>
</template>
