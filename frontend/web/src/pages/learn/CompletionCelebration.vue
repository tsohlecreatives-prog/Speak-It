<script setup lang="ts">
/**
 * A small celebration when a lesson is marked done: a glowing tick with a burst of sparks that fades by itself.
 * Finishing the whole course opens a dialog that stays until closed. With reduced motion there is no movement, just
 * the tick or card. The message is also announced to screen readers.
 */
import { computed, onBeforeUnmount, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import BaseButton from '@/components/ui/BaseButton.vue'
import BaseDialog from '@/components/ui/BaseDialog.vue'

const kind = defineModel<'lesson' | 'course' | null>({ required: true })
const { t } = useI18n()

const courseOpen = computed({
  get: () => kind.value === 'course',
  set: (open: boolean) => {
    if (!open) kind.value = null
  },
})

let timer: ReturnType<typeof setTimeout> | undefined
watch(kind, (value) => {
  clearTimeout(timer)
  if (value === 'lesson') timer = setTimeout(() => (kind.value = null), 1800)
})
onBeforeUnmount(() => clearTimeout(timer))

/** Twelve sparks spread round the circle; their direction is set per spark with CSS variables. */
const sparks = Array.from({ length: 12 }, (_, i) => ({
  angle: `${i * 30}deg`,
  colour: ['var(--es-primary)', 'var(--es-accent)', 'var(--es-warm-fill)', 'var(--es-success)'][i % 4],
}))
</script>

<template>
  <p class="sr-only" role="status">
    {{
      kind === 'course'
        ? t('pages.lesson.celebrate.course')
        : kind === 'lesson'
          ? t('pages.lesson.celebrate.lesson')
          : ''
    }}
  </p>

  <Transition
    enter-from-class="opacity-0"
    leave-to-class="opacity-0"
    enter-active-class="transition duration-200 motion-reduce:transition-none"
    leave-active-class="transition duration-300 motion-reduce:transition-none"
  >
    <div
      v-if="kind === 'lesson'"
      class="pointer-events-none fixed inset-0 z-40 grid place-items-center"
      aria-hidden="true"
    >
      <div class="relative grid place-items-center">
        <span
          v-for="(spark, i) in sparks"
          :key="i"
          class="celebrate-spark absolute size-2.5 rounded-full"
          :style="{ '--angle': spark.angle, background: spark.colour }"
        />
        <span
          class="celebrate-pop grid size-24 place-items-center rounded-full bg-success text-white shadow-glow-success"
        >
          <svg viewBox="0 0 20 20" fill="currentColor" class="size-12">
            <path
              fill-rule="evenodd"
              d="M16.7 5.3a1 1 0 0 1 0 1.4l-8 8a1 1 0 0 1-1.4 0l-4-4a1 1 0 1 1 1.4-1.4L8 12.6l7.3-7.3a1 1 0 0 1 1.4 0Z"
              clip-rule="evenodd"
            />
          </svg>
        </span>
        <span
          class="glass-strong absolute top-full mt-4 rounded-full px-4 py-1.5 font-semibold whitespace-nowrap text-text"
        >
          {{ t('pages.lesson.celebrate.lessonShort') }}
        </span>
      </div>
    </div>
  </Transition>

  <BaseDialog v-model:open="courseOpen" :title="t('pages.lesson.celebrate.courseTitle')">
    <div class="flex flex-col items-center gap-4 py-2 text-center">
      <div class="relative grid place-items-center" aria-hidden="true">
        <span
          v-for="(spark, i) in sparks"
          :key="i"
          class="celebrate-spark absolute size-3 rounded-full"
          :style="{ '--angle': spark.angle, background: spark.colour }"
        />
        <span
          class="celebrate-pop grid size-20 place-items-center rounded-full bg-warm-fill text-slate-900 shadow-glow-accent"
        >
          <svg viewBox="0 0 24 24" fill="currentColor" class="size-10">
            <path
              d="M7 3h10v2h3a1 1 0 0 1 1 1v2a5 5 0 0 1-4.6 5A5 5 0 0 1 13 15.9V18h3v3H8v-3h3v-2.1A5 5 0 0 1 7.6 13 5 5 0 0 1 3 8V6a1 1 0 0 1 1-1h3V3Zm0 4H5v1a3 3 0 0 0 2 2.8V7Zm10 0v3.8A3 3 0 0 0 19 8V7h-2Z"
            />
          </svg>
        </span>
      </div>
      <p class="text-muted">{{ t('pages.lesson.celebrate.courseBody') }}</p>
    </div>
    <template #footer>
      <BaseButton variant="secondary" @click="kind = null">{{ t('pages.lesson.celebrate.stay') }}</BaseButton>
      <RouterLink
        :to="{ name: 'catalogue' }"
        class="inline-flex min-h-11 items-center rounded-lg bg-primary px-4 font-semibold text-on-primary shadow-glow-primary hover:bg-primary-hover"
      >
        {{ t('pages.lesson.celebrate.findNext') }}
      </RouterLink>
    </template>
  </BaseDialog>
</template>

<style scoped>
.celebrate-pop {
  animation: celebrate-pop 420ms cubic-bezier(0.34, 1.56, 0.64, 1);
}
.celebrate-spark {
  opacity: 0;
  animation: celebrate-spark 900ms ease-out forwards;
}
@keyframes celebrate-pop {
  from {
    transform: scale(0.4);
    opacity: 0;
  }
}
@keyframes celebrate-spark {
  0% {
    opacity: 1;
    transform: rotate(var(--angle)) translateY(0) scale(1);
  }
  100% {
    opacity: 0;
    transform: rotate(var(--angle)) translateY(-90px) scale(0.4);
  }
}
@media (prefers-reduced-motion: reduce) {
  .celebrate-pop {
    animation: none;
  }
  .celebrate-spark {
    display: none;
  }
}
</style>
