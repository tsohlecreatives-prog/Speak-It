<script setup lang="ts">
/**
 * Home. A hero with a greeting and a few numbers, then two columns on wide screens: what to do next (continue card,
 * courses) and what else is useful (children, recommended courses, a tip). Phones stack the same blocks in order.
 * Staff get a short version with their tools.
 */
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import { daysLeft, useEnrolments, usePublishedCourses } from '@/api/learning'
import { useSession } from '@/api/session'
import BaseBadge from '@/components/ui/BaseBadge.vue'
import ContinueCard from '@/pages/learn/ContinueCard.vue'
import EnrolmentCard from '@/pages/learn/EnrolmentCard.vue'
import { trackFill } from '@/pages/learn/learner'
import { isAdmin } from '@/router/guards'

const { t } = useI18n()
const session = useSession()
const me = computed(() => session.data.value)

const isGuardian = computed(() => me.value?.user.kind === 'Holder' && me.value.account?.type === 'Guardian')
const isStaff = computed(() => me.value?.user.kind === 'Staff')
const admin = computed(() => isAdmin(me.value ?? null))

const enrolments = useEnrolments()
const courses = usePublishedCourses()

/** Courses with access, newest first; "My learning" has the rest. */
const active = computed(() => (enrolments.data.value ?? []).filter((e) => e.hasAccess))
const recent = computed(() => active.value.slice(0, 4))
const learnerName = (id: string) => me.value?.learners.find((l) => l.id === id)?.displayName ?? ''

/** An adult or a child is their own (only) learner; guardians and staff are greeted by their email. */
const name = computed(() => {
  const self = isGuardian.value || isStaff.value ? undefined : me.value?.learners[0]
  return self?.displayName ?? me.value?.user.email ?? me.value?.user.userName ?? ''
})

/** "Good morning" and so on, by the time of day on this device. */
const greeting = computed(() => {
  const hour = new Date().getHours()
  return t(`pages.dashboard.greeting.${hour < 12 ? 'morning' : hour < 18 ? 'afternoon' : 'evening'}`)
})

const lessonsDone = computed(() => active.value.reduce((n, e) => n + Number(e.lessonsDone), 0))
/** The soonest trial end among open trials, or null when there are none. */
const trialDays = computed(() => {
  const days = active.value.filter((e) => e.trialEndsAt).map((e) => daysLeft(e.trialEndsAt))
  return days.length > 0 ? Math.min(...days) : null
})

/** Up to three published courses not started yet, from the learner's own track first. */
const recommended = computed(() => {
  const started = new Set((enrolments.data.value ?? []).map((e) => e.courseId))
  const open = (courses.data.value ?? []).filter((c) => !started.has(c.id))
  const ownTrack = new Set(
    (courses.data.value ?? []).filter((c) => started.has(c.id)).map((c) => c.trackCode),
  )
  return [...open]
    .sort((a, b) => Number(ownTrack.has(b.trackCode)) - Number(ownTrack.has(a.trackCode)))
    .slice(0, 3)
})

/** A different tip each day, the same all day. Keep in step with pages.dashboard.tips in the locale files. */
const TIP_COUNT = 5
const tip = computed(() => t(`pages.dashboard.tips[${Math.floor(Date.now() / 86_400_000) % TIP_COUNT}]`))

const steps = ['choose', 'trial', 'daily'] as const
</script>

<template>
  <div v-if="me" class="flex flex-col gap-6 lg:gap-8">
    <!-- Hero: greeting on the start side, a few numbers on the end side. -->
    <header
      class="glass relative overflow-hidden rounded-3xl p-6 sm:p-8 lg:flex lg:items-center lg:justify-between lg:gap-8"
    >
      <div
        class="pointer-events-none absolute -start-24 -top-24 size-72 rounded-full bg-primary/15 blur-3xl"
        aria-hidden="true"
      />
      <div
        class="pointer-events-none absolute -end-16 -bottom-28 size-72 rounded-full bg-accent/10 blur-3xl"
        aria-hidden="true"
      />
      <div class="relative flex flex-col gap-2">
        <p class="text-sm font-semibold tracking-wide text-primary uppercase">{{ greeting }}</p>
        <h1 class="text-3xl font-semibold text-text sm:text-4xl">
          {{ t('pages.dashboard.welcome', { name }) }}
        </h1>
        <p class="text-lg text-muted">
          {{ isStaff ? t('pages.dashboard.staff') : t('pages.dashboard.tagline') }}
        </p>
      </div>

      <dl v-if="!isStaff" class="relative mt-6 grid grid-cols-3 gap-3 lg:mt-0 lg:w-[30rem] lg:shrink-0">
        <div class="flex flex-col gap-1 rounded-2xl bg-surface/70 p-4 text-center">
          <dt class="order-2 text-sm text-muted">{{ t('pages.dashboard.stats.courses', active.length) }}</dt>
          <dd class="order-1 text-3xl font-bold text-primary">{{ active.length }}</dd>
        </div>
        <div class="flex flex-col gap-1 rounded-2xl bg-surface/70 p-4 text-center">
          <dt class="order-2 text-sm text-muted">{{ t('pages.dashboard.stats.lessons', lessonsDone) }}</dt>
          <dd class="order-1 text-3xl font-bold text-success">{{ lessonsDone }}</dd>
        </div>
        <div class="flex flex-col gap-1 rounded-2xl bg-surface/70 p-4 text-center">
          <dt class="order-2 text-sm text-muted">
            {{ t('pages.dashboard.stats.trialDays', trialDays ?? 0) }}
          </dt>
          <dd class="order-1 text-3xl font-bold text-accent">{{ trialDays ?? '–' }}</dd>
        </div>
      </dl>

      <RouterLink
        v-else-if="admin"
        :to="{ name: 'admin-courses' }"
        class="relative mt-6 inline-flex min-h-12 items-center rounded-xl bg-primary px-6 text-lg font-semibold text-on-primary shadow-glow-primary hover:bg-primary-hover lg:mt-0"
      >
        {{ t('pages.dashboard.manageCourses') }}
      </RouterLink>
    </header>

    <div v-if="!isStaff" class="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(18rem,1fr)] lg:gap-8">
      <!-- Main column: what to do next. -->
      <div class="flex min-w-0 flex-col gap-6 lg:gap-8">
        <ContinueCard
          v-if="recent[0]"
          :enrolment="recent[0]"
          :learner-name="isGuardian ? learnerName(recent[0].learnerId) : undefined"
        />

        <section
          v-else-if="enrolments.data.value"
          aria-labelledby="start-heading"
          class="glass flex flex-col gap-6 rounded-3xl p-6 sm:p-8"
        >
          <div class="flex flex-col gap-2">
            <h2 id="start-heading" class="text-2xl font-semibold">
              {{ t('pages.dashboard.start.heading') }}
            </h2>
            <p class="text-muted">{{ t('pages.dashboard.noCourses') }}</p>
          </div>
          <ol class="grid gap-3 sm:grid-cols-3">
            <li
              v-for="(step, i) in steps"
              :key="step"
              class="flex items-start gap-3 rounded-2xl bg-surface/70 p-4"
            >
              <span
                class="grid size-9 shrink-0 place-items-center rounded-full bg-primary font-bold text-on-primary shadow-glow-primary"
                aria-hidden="true"
              >
                {{ i + 1 }}
              </span>
              <span class="pt-1.5 font-medium">{{ t(`pages.dashboard.start.${step}`) }}</span>
            </li>
          </ol>
          <RouterLink
            :to="{ name: 'catalogue' }"
            class="inline-flex min-h-12 items-center self-start rounded-xl bg-primary px-6 text-lg font-semibold text-on-primary shadow-glow-primary hover:bg-primary-hover"
          >
            {{ t('pages.dashboard.browseCourses') }}
          </RouterLink>
        </section>

        <!-- With one course the continue card already shows it; the list starts at two. -->
        <section v-if="recent.length > 1" aria-labelledby="courses-heading" class="flex flex-col gap-4">
          <div class="flex flex-wrap items-center justify-between gap-3">
            <h2 id="courses-heading" class="text-xl font-semibold">
              {{ isGuardian ? t('pages.dashboard.childrenCourses') : t('pages.dashboard.yourCourses') }}
            </h2>
            <RouterLink
              :to="{ name: 'my-learning' }"
              class="inline-flex min-h-11 items-center text-primary underline"
            >
              {{ t('pages.dashboard.seeAll') }}
            </RouterLink>
          </div>
          <ul class="grid gap-4 sm:grid-cols-2">
            <li v-for="enrolment in recent" :key="enrolment.id">
              <EnrolmentCard
                :enrolment="enrolment"
                :learner-name="isGuardian ? learnerName(enrolment.learnerId) : undefined"
              />
            </li>
          </ul>
        </section>
      </div>

      <!-- Side column: children, more courses, a tip. -->
      <aside class="flex flex-col gap-6" :aria-label="t('pages.dashboard.sideLabel')">
        <section
          v-if="isGuardian"
          aria-labelledby="children-heading"
          class="glass flex flex-col gap-4 rounded-3xl p-5"
        >
          <h2 id="children-heading" class="text-lg font-semibold">{{ t('pages.dashboard.children') }}</h2>
          <p v-if="me.learners.length === 0" class="text-muted">{{ t('pages.dashboard.noChildren') }}</p>
          <ul v-else class="flex flex-col divide-y divide-border">
            <li v-for="child in me.learners" :key="child.id" class="flex flex-col gap-1 py-3 first:pt-0">
              <p class="font-medium">{{ child.displayName }}</p>
              <p class="text-sm text-muted">
                {{
                  t('pages.dashboard.childDetails', { username: child.username ?? '', year: child.birthYear })
                }}
              </p>
              <RouterLink
                :to="`/children/${child.id}/pin`"
                class="inline-flex min-h-11 items-center self-start text-sm text-primary underline"
              >
                {{ t('pages.dashboard.setPin', { name: child.displayName }) }}
              </RouterLink>
            </li>
          </ul>
          <RouterLink
            to="/children/new"
            class="inline-flex min-h-11 items-center justify-center rounded-lg border border-border font-semibold text-text hover:border-primary hover:text-primary"
          >
            {{ t('pages.dashboard.addChild') }}
          </RouterLink>
        </section>

        <section
          v-if="recommended.length > 0"
          aria-labelledby="recommended-heading"
          class="glass flex flex-col gap-3 rounded-3xl p-5"
        >
          <h2 id="recommended-heading" class="text-lg font-semibold">
            {{ t('pages.dashboard.recommended') }}
          </h2>
          <ul class="flex flex-col gap-2">
            <li v-for="course in recommended" :key="course.id">
              <RouterLink
                :to="{ name: 'course', params: { courseId: course.id } }"
                class="group flex min-h-11 items-center gap-3 rounded-xl p-2 hover:bg-surface-muted"
              >
                <span
                  :class="['h-10 w-1.5 shrink-0 rounded-full', trackFill(course.trackCode)]"
                  aria-hidden="true"
                />
                <span class="flex min-w-0 flex-1 flex-col">
                  <span class="truncate font-medium group-hover:text-primary">{{ course.title }}</span>
                  <span class="text-sm text-muted">
                    {{ t(`pages.admin.tracks.${course.trackCode}`, course.trackCode) }}
                  </span>
                </span>
                <BaseBadge tone="primary">{{ course.level }}</BaseBadge>
              </RouterLink>
            </li>
          </ul>
          <RouterLink
            :to="{ name: 'catalogue' }"
            class="inline-flex min-h-11 items-center text-sm text-primary underline"
          >
            {{ t('pages.dashboard.browseCourses') }}
          </RouterLink>
        </section>

        <section aria-labelledby="tip-heading" class="glass flex gap-4 rounded-3xl p-5">
          <span
            class="grid size-11 shrink-0 place-items-center rounded-full bg-warm-fill text-slate-900"
            aria-hidden="true"
          >
            <svg viewBox="0 0 20 20" fill="currentColor" class="size-6">
              <path
                d="M10 1a6 6 0 0 0-3.8 10.65c.5.4.8.96.8 1.6V14h6v-.75c0-.64.3-1.2.8-1.6A6 6 0 0 0 10 1ZM7.5 16a.5.5 0 0 0 0 1h5a.5.5 0 0 0 0-1h-5Zm1 2a.5.5 0 0 0 0 1h3a.5.5 0 0 0 0-1h-3Z"
              />
            </svg>
          </span>
          <div class="flex flex-col gap-1">
            <h2 id="tip-heading" class="font-semibold">{{ t('pages.dashboard.tipHeading') }}</h2>
            <p class="text-muted">{{ tip }}</p>
          </div>
        </section>
      </aside>
    </div>
  </div>
  <p v-else role="status">{{ t('common.loading') }}</p>
</template>
