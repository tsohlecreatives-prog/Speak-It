<script setup lang="ts">
/** One enrolment on "My learning": course, learner (for guardians), trial time left and progress. */
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import { daysLeft, useEnrolmentOutline, type Enrolment } from '@/api/learning'
import BaseBadge from '@/components/ui/BaseBadge.vue'
import ProgressBar from '@/components/ui/ProgressBar.vue'
import { useProgress } from '@/composables/useProgress'

const props = defineProps<{ enrolment: Enrolment; learnerName?: string }>()

const { t } = useI18n()
const outline = useEnrolmentOutline(() => props.enrolment.id)
const progress = useProgress(() => props.enrolment.id)

const itemIds = computed(() => (outline.data.value?.modules ?? []).flatMap((m) => m.items.map((i) => i.id)))
const done = computed(() => progress.count(itemIds.value))
const left = computed(() => daysLeft(props.enrolment.trialEndsAt))
const ended = computed(() => !props.enrolment.hasAccess)
</script>

<template>
  <article class="glass glow-hover flex h-full flex-col gap-4 rounded-2xl p-5">
    <div class="flex flex-wrap items-start justify-between gap-2">
      <div class="flex flex-col gap-1">
        <p v-if="learnerName" class="text-sm font-medium text-muted">
          {{ t('pages.myLearning.forLearner', { name: learnerName }) }}
        </p>
        <h3 class="text-lg font-semibold text-text">{{ enrolment.courseTitle }}</h3>
      </div>
      <BaseBadge :tone="ended ? 'neutral' : 'accent'">
        {{ ended ? t('pages.myLearning.ended') : t('pages.myLearning.freeTrial') }}
      </BaseBadge>
    </div>

    <p v-if="!ended" class="text-sm" :class="left <= 2 ? 'font-semibold text-warm' : 'text-muted'">
      {{ t('pages.myLearning.daysLeft', left) }}
    </p>
    <p v-else class="text-sm text-muted">{{ t('pages.myLearning.endedNote') }}</p>

    <ProgressBar
      v-if="itemIds.length > 0"
      :value="done"
      :max="itemIds.length"
      :label="t('pages.myLearning.progress', { done, total: itemIds.length })"
      :show-value="false"
      :tone="done === itemIds.length ? 'success' : 'primary'"
    />

    <RouterLink
      :to="{ name: 'lesson', params: { enrolmentId: enrolment.id } }"
      class="mt-auto inline-flex min-h-11 items-center justify-center rounded-lg px-4 font-semibold transition-shadow"
      :class="
        ended
          ? 'border border-border text-text hover:bg-surface-muted'
          : 'bg-primary text-on-primary hover:bg-primary-hover hover:shadow-glow-primary'
      "
    >
      {{
        ended
          ? t('pages.myLearning.review')
          : done > 0
            ? t('pages.myLearning.continue')
            : t('pages.myLearning.start')
      }}
    </RouterLink>
  </article>
</template>
