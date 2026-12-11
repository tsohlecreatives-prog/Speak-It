<script setup lang="ts">
/** The course outline beside a lesson: every item with done, open or locked state. The current one is marked. */
import { useI18n } from 'vue-i18n'
import { RouterLink } from 'vue-router'

import type { EnrolmentOutline } from '@/api/learning'

defineProps<{ outline: EnrolmentOutline; currentId: string | null; isDone: (id: string) => boolean }>()

const { t } = useI18n()
</script>

<template>
  <nav :aria-label="t('pages.lesson.outline')" class="flex flex-col gap-5">
    <section v-for="module in outline.modules" :key="module.id" class="flex flex-col gap-1">
      <h2 class="px-2 text-sm font-semibold tracking-wide text-muted uppercase">
        {{ t('pages.lesson.weekShort', { week: Number(module.week) }) }} · {{ module.title }}
      </h2>
      <ol class="flex flex-col">
        <li v-for="item in module.items" :key="item.id">
          <RouterLink
            :to="{ name: 'lesson', params: { enrolmentId: outline.enrolment.id, itemId: item.id } }"
            :aria-current="item.id === currentId ? 'page' : undefined"
            class="flex min-h-11 items-center gap-3 rounded-md px-2 py-2 text-start hover:bg-surface-muted"
            :class="item.id === currentId ? 'bg-surface-muted font-semibold text-text' : 'text-text'"
          >
            <span
              class="grid size-6 shrink-0 place-items-center rounded-full border text-xs"
              :class="
                isDone(item.id)
                  ? 'border-success bg-success text-white'
                  : item.access === 'Locked'
                    ? 'border-border text-muted'
                    : 'border-primary text-primary'
              "
              aria-hidden="true"
            >
              <svg v-if="isDone(item.id)" viewBox="0 0 20 20" fill="currentColor" class="size-4">
                <path
                  fill-rule="evenodd"
                  d="M16.7 5.3a1 1 0 0 1 0 1.4l-8 8a1 1 0 0 1-1.4 0l-4-4a1 1 0 1 1 1.4-1.4L8 12.6l7.3-7.3a1 1 0 0 1 1.4 0Z"
                  clip-rule="evenodd"
                />
              </svg>
              <svg
                v-else-if="item.access === 'Locked'"
                viewBox="0 0 20 20"
                fill="currentColor"
                class="size-3.5"
              >
                <path
                  fill-rule="evenodd"
                  d="M10 1a4.5 4.5 0 0 0-4.5 4.5V9H5a2 2 0 0 0-2 2v6a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-6a2 2 0 0 0-2-2h-.5V5.5A4.5 4.5 0 0 0 10 1Zm3 8V5.5a3 3 0 1 0-6 0V9h6Z"
                  clip-rule="evenodd"
                />
              </svg>
            </span>
            <span class="flex min-w-0 flex-col">
              <span class="truncate">{{ item.title }}</span>
              <span class="text-xs font-normal text-muted">
                {{ t(`pages.admin.itemTypes.${item.type}`) }} ·
                {{ t('pages.admin.builder.minutes', Number(item.estimatedMinutes)) }}
                <template v-if="isDone(item.id)"> · {{ t('pages.lesson.doneShort') }}</template>
                <template v-else-if="item.access === 'Locked'">
                  · {{ t('pages.lesson.lockedShort') }}</template
                >
              </span>
            </span>
          </RouterLink>
        </li>
      </ol>
    </section>
  </nav>
</template>
