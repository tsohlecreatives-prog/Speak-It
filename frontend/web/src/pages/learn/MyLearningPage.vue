<script setup lang="ts">
/** Everything the account is learning: a learner's own courses, or each child's for a guardian. */
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import { useEnrolments } from '@/api/learning'
import EmptyState from '@/components/ui/EmptyState.vue'
import ErrorState from '@/components/ui/ErrorState.vue'
import SkeletonBlock from '@/components/ui/SkeletonBlock.vue'

import EnrolmentCard from './EnrolmentCard.vue'
import { useLearnerRole } from './learner'

const { t } = useI18n()
const query = useEnrolments()
const { isGuardian, learnerName } = useLearnerRole()

/** Courses with access first, then ended ones. */
const enrolments = computed(() =>
  [...(query.data.value ?? [])].sort((a, b) => Number(b.hasAccess) - Number(a.hasAccess)),
)
</script>

<template>
  <div class="flex flex-col gap-6">
    <header class="flex flex-wrap items-end justify-between gap-3">
      <div class="flex flex-col gap-1">
        <h1 class="text-3xl font-semibold text-text">{{ t('pages.myLearning.heading') }}</h1>
        <p class="text-muted">
          {{ isGuardian ? t('pages.myLearning.introGuardian') : t('pages.myLearning.intro') }}
        </p>
      </div>
      <RouterLink
        :to="{ name: 'catalogue' }"
        class="inline-flex min-h-11 items-center text-primary underline"
      >
        {{ t('pages.myLearning.browse') }}
      </RouterLink>
    </header>

    <ErrorState v-if="query.isError.value" @retry="query.refetch()" />
    <div v-else-if="!query.data.value" class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
      <SkeletonBlock v-for="n in 2" :key="n" class="h-48" />
    </div>
    <EmptyState
      v-else-if="enrolments.length === 0"
      :title="t('pages.myLearning.emptyTitle')"
      :body="t('pages.myLearning.emptyBody')"
    >
      <RouterLink
        :to="{ name: 'catalogue' }"
        class="inline-flex min-h-11 items-center rounded-md bg-primary px-4 font-semibold text-on-primary hover:bg-primary-hover"
      >
        {{ t('pages.myLearning.browse') }}
      </RouterLink>
    </EmptyState>
    <ul v-else class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
      <li v-for="enrolment in enrolments" :key="enrolment.id">
        <EnrolmentCard
          :enrolment="enrolment"
          :learner-name="isGuardian ? learnerName(enrolment.learnerId) : undefined"
        />
      </li>
    </ul>
  </div>
</template>
