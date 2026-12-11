<script setup lang="ts">
/**
 * One published course: what it covers, week by week, and how to start. Account holders start the free trial
 * here (Stage 3 D1/D2); guardians choose which child it is for. Learners already on the course go straight in.
 */
import { useQueryClient } from '@tanstack/vue-query'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink, useRouter } from 'vue-router'

import { startTrial, useEnrolments, usePublishedCourse } from '@/api/learning'
import FormAlert from '@/components/FormAlert.vue'
import BaseBadge from '@/components/ui/BaseBadge.vue'
import BaseBreadcrumbs from '@/components/ui/BaseBreadcrumbs.vue'
import BaseButton from '@/components/ui/BaseButton.vue'
import BaseCard from '@/components/ui/BaseCard.vue'
import BaseDialog from '@/components/ui/BaseDialog.vue'
import BaseRadioGroup, { type RadioOption } from '@/components/ui/BaseRadioGroup.vue'
import ErrorState from '@/components/ui/ErrorState.vue'
import SkeletonBlock from '@/components/ui/SkeletonBlock.vue'
import { useToast } from '@/composables/useToast'

import { studyTime, trackFill, useLearnerRole } from './learner'

const props = defineProps<{ courseId: string }>()

const { t } = useI18n()
const router = useRouter()
const queryClient = useQueryClient()
const toast = useToast()
const query = usePublishedCourse(() => props.courseId)
const enrolments = useEnrolments()
const { isHolder, isGuardian, learners, learnerName } = useLearnerRole()

const detail = computed(() => query.data.value)
const course = computed(() => detail.value?.course)

/** This course's open enrolments on the account (a child only sees their own). */
const current = computed(() =>
  (enrolments.data.value ?? []).filter((e) => e.courseId === props.courseId && e.status !== 'Ended'),
)
/** Learners on the account who could still start this course. */
const available = computed(() =>
  learners.value.filter((l) => !current.value.some((e) => e.learnerId === l.id)),
)
const learnerOptions = computed<RadioOption<string>[]>(() =>
  available.value.map((l) => ({ value: l.id, label: l.displayName })),
)

/**
 * On phones the start button scrolls away with the course summary; once it is out of view a copy sits above the tab
 * bar, so starting is always one tap away. Wider screens show the summary beside the button, so they skip it.
 */
const actions = ref<HTMLElement | null>(null)
const actionsInView = ref(true)
let observer: IntersectionObserver | undefined
watch(actions, (el) => {
  observer?.disconnect()
  if (!el || typeof IntersectionObserver === 'undefined') return
  observer = new IntersectionObserver(([entry]) => (actionsInView.value = entry?.isIntersecting ?? true))
  observer.observe(el)
})
onBeforeUnmount(() => observer?.disconnect())

const choosing = ref(false)
const chosen = ref('')
const starting = ref(false)
const error = ref('')

function onStart(): void {
  error.value = ''
  if (isGuardian.value) {
    chosen.value = available.value[0]?.id ?? ''
    choosing.value = true
    return
  }
  const self = learners.value[0]
  if (self) void begin(self.id)
}

async function begin(learnerId: string): Promise<void> {
  starting.value = true
  const result = await startTrial(queryClient, { learnerId, courseId: props.courseId })
  starting.value = false
  if (!result.ok) {
    error.value = t(`errors.${result.problem.code}`, t('errors.generic'))
    choosing.value = false
    return
  }
  choosing.value = false
  toast.show(t('pages.course.started'))
  await router.push({ name: 'lesson', params: { enrolmentId: result.enrolment.id } })
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <BaseBreadcrumbs
      :items="[
        { label: t('pages.catalogue.heading'), to: { name: 'catalogue' } },
        { label: course?.title ?? t('common.loading') },
      ]"
    />

    <ErrorState
      v-if="query.isError.value"
      :title="t('errors.catalogue.course_not_found')"
      @retry="query.refetch()"
    />
    <SkeletonBlock v-else-if="!detail || !course" class="h-96" />

    <template v-else>
      <section class="glass overflow-hidden rounded-3xl">
        <div :class="['h-2', trackFill(course.trackCode)]" aria-hidden="true" />
        <div class="grid gap-6 p-6 md:grid-cols-[1fr_auto] md:items-start">
          <div class="flex flex-col gap-3">
            <p class="flex flex-wrap items-center gap-2 text-sm">
              <BaseBadge tone="primary">{{ t('pages.catalogue.level', { level: course.level }) }}</BaseBadge>
              <span class="text-muted">{{
                t(`pages.admin.tracks.${course.trackCode}`, course.trackCode)
              }}</span>
            </p>
            <h1 class="text-3xl font-semibold text-text">{{ course.title }}</h1>
            <p class="max-w-2xl text-lg text-muted">{{ course.summary }}</p>
            <ul class="flex flex-wrap gap-x-4 gap-y-1 text-sm text-muted">
              <li>{{ t('pages.catalogue.weeks', Number(course.weeks)) }}</li>
              <li>{{ t('pages.catalogue.lessons', Number(course.itemCount)) }}</li>
              <li>{{ studyTime(t, Number(course.totalMinutes)) }}</li>
            </ul>
          </div>

          <div ref="actions" class="flex flex-col gap-3 md:w-72">
            <RouterLink
              v-for="enrolment in current"
              :key="enrolment.id"
              :to="{ name: 'lesson', params: { enrolmentId: enrolment.id } }"
              class="inline-flex min-h-11 items-center justify-center rounded-lg bg-primary px-4 font-semibold text-on-primary shadow-glow-primary hover:bg-primary-hover"
            >
              {{
                isGuardian
                  ? t('pages.course.continueFor', { name: learnerName(enrolment.learnerId) })
                  : t('pages.course.continue')
              }}
            </RouterLink>

            <template v-if="isHolder && available.length > 0">
              <BaseButton variant="accent" size="lg" block :loading="starting && !choosing" @click="onStart">
                {{ t('pages.course.startTrial') }}
              </BaseButton>
              <p class="text-sm text-muted">{{ t('pages.course.trialNote') }}</p>
            </template>
            <template v-else-if="isGuardian && learners.length === 0">
              <p class="text-muted">{{ t('pages.course.addChildFirst') }}</p>
              <RouterLink :to="{ name: 'add-child' }" class="text-primary underline">
                {{ t('pages.dashboard.addChild') }}
              </RouterLink>
            </template>
            <p v-else-if="!isHolder && current.length === 0" class="text-muted">
              {{ t('pages.course.askGuardian') }}
            </p>

            <FormAlert v-if="error">{{ error }}</FormAlert>
          </div>
        </div>
      </section>

      <section aria-labelledby="outline-heading" class="flex flex-col gap-4">
        <h2 id="outline-heading" class="text-xl font-semibold">{{ t('pages.course.outline') }}</h2>
        <BaseCard v-for="module in detail.modules" :key="module.id" as="article" glass>
          <h3 class="mb-3 font-semibold">
            {{ t('pages.lesson.weekHeading', { week: Number(module.week), title: module.title }) }}
          </h3>
          <ol class="flex flex-col divide-y divide-border">
            <li v-for="item in module.items" :key="item.id" class="flex flex-wrap items-center gap-2 py-2">
              <BaseBadge>{{ t(`pages.admin.itemTypes.${item.type}`) }}</BaseBadge>
              <span class="me-auto">{{ item.title }}</span>
              <BaseBadge v-if="item.isFreePreview" tone="success">{{
                t('pages.course.freePreview')
              }}</BaseBadge>
              <span class="text-sm text-muted">
                {{ t('pages.admin.builder.minutes', Number(item.estimatedMinutes)) }}
              </span>
            </li>
          </ol>
        </BaseCard>
      </section>
    </template>

    <Transition
      enter-from-class="translate-y-full opacity-0"
      leave-to-class="translate-y-full opacity-0"
      enter-active-class="transition duration-200 motion-reduce:transition-none"
      leave-active-class="transition duration-150 motion-reduce:transition-none"
    >
      <div
        v-if="course && isHolder && available.length > 0 && !actionsInView"
        class="glass-strong above-tabbar fixed inset-x-0 z-20 flex items-center gap-3 rounded-t-2xl px-4 py-3 md:hidden"
      >
        <p class="min-w-0 flex-1 truncate font-semibold">{{ course.title }}</p>
        <BaseButton variant="accent" :loading="starting && !choosing" @click="onStart">
          {{ t('pages.course.startTrialShort') }}
        </BaseButton>
      </div>
    </Transition>

    <BaseDialog v-model:open="choosing" :title="t('pages.course.chooseLearner')">
      <form id="choose-learner" class="flex flex-col gap-4" @submit.prevent="begin(chosen)">
        <BaseRadioGroup
          v-model="chosen"
          name="learner"
          :legend="t('pages.course.chooseLearnerLegend')"
          :options="learnerOptions"
          layout="card"
        />
        <p class="text-sm text-muted">{{ t('pages.course.trialNote') }}</p>
      </form>
      <template #footer>
        <BaseButton variant="secondary" @click="choosing = false">{{ t('common.cancel') }}</BaseButton>
        <BaseButton type="submit" form="choose-learner" :loading="starting" :disabled="!chosen">
          {{ t('pages.course.startTrialFor') }}
        </BaseButton>
      </template>
    </BaseDialog>
  </div>
</template>
