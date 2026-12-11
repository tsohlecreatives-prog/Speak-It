<script setup lang="ts">
/** Who is signed in, display settings (theme, larger text) and sign out. Used in the header menu and the phone drawer. */
import { useQueryClient } from '@tanstack/vue-query'
import { computed, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRouter } from 'vue-router'

import { api, type MeResponse } from '@/api'
import { invalidateSession } from '@/api/session'
import BaseAvatar from '@/components/ui/BaseAvatar.vue'
import { displayNameOf } from '@/components/layout/nav'
import { usePreferencesStore, type ThemeChoice } from '@/stores/preferences'

const props = defineProps<{ me: MeResponse }>()
const emit = defineEmits<{ done: [] }>()

const { t } = useI18n()
const preferences = usePreferencesStore()
const queryClient = useQueryClient()
const router = useRouter()
const themeLegend = useId()
const idBase = useId()

const name = computed(() => displayNameOf(props.me))
const themes: ThemeChoice[] = ['system', 'light', 'dark']

async function signOut(): Promise<void> {
  await api.client.POST('/api/v1/auth/sign-out')
  emit('done')
  await invalidateSession(queryClient)
  await router.push({ name: 'sign-in' })
}
</script>

<template>
  <div class="flex flex-col gap-5">
    <div class="flex items-center gap-3">
      <BaseAvatar :name="name" size="lg" />
      <div class="min-w-0">
        <p class="truncate font-semibold text-text">{{ name }}</p>
        <p v-if="me.user.email && me.user.email !== name" class="truncate text-sm text-muted">{{ me.user.email }}</p>
      </div>
    </div>

    <fieldset class="flex flex-col gap-2">
      <legend :id="themeLegend" class="mb-2 text-sm font-semibold text-muted">{{ t('preferences.theme') }}</legend>
      <div class="grid grid-cols-3 gap-1 rounded-lg bg-surface-muted p-1">
        <label
          v-for="choice in themes"
          :key="choice"
          :for="`${idBase}-${choice}`"
          class="flex min-h-11 cursor-pointer items-center justify-center rounded-md px-2 text-sm font-medium transition-colors has-[:checked]:bg-surface has-[:checked]:text-primary has-[:checked]:shadow-glow-primary has-[:focus-visible]:outline-3 has-[:focus-visible]:outline-focus"
        >
          <input
            :id="`${idBase}-${choice}`"
            v-model="preferences.theme"
            type="radio"
            :name="`${idBase}-theme`"
            :value="choice"
            class="sr-only"
            @change="preferences.setTheme(choice)"
          />
          {{ t(`preferences.themes.${choice}`) }}
        </label>
      </div>
    </fieldset>

    <label :for="`${idBase}-large`" class="flex min-h-11 cursor-pointer items-center justify-between gap-3">
      <span class="font-medium">{{ t('preferences.largerText') }}</span>
      <input
        :id="`${idBase}-large`"
        type="checkbox"
        role="switch"
        class="peer sr-only"
        :checked="preferences.largeText"
        @change="preferences.toggleLargeText()"
      />
      <span
        class="relative h-7 w-12 shrink-0 rounded-full bg-border transition-colors peer-checked:bg-primary peer-checked:shadow-glow-primary peer-focus-visible:outline-3 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-focus after:absolute after:start-1 after:top-1 after:size-5 after:rounded-full after:bg-white after:shadow after:transition-transform peer-checked:after:translate-x-5 rtl:peer-checked:after:-translate-x-5"
        aria-hidden="true"
      />
    </label>

    <RouterLink
      v-if="me.user.kind !== 'Child'"
      :to="{ name: me.user.kind === 'Staff' ? 'two-factor-setup' : 'security' }"
      class="flex min-h-11 items-center rounded-md px-1 font-medium text-primary underline-offset-4 hover:underline"
      @click="emit('done')"
    >
      {{ t('app.security') }}
    </RouterLink>

    <button
      type="button"
      class="min-h-11 rounded-md border border-border px-4 font-semibold text-text transition-colors hover:border-danger hover:text-danger"
      @click="signOut"
    >
      {{ t('app.signOut') }}
    </button>
  </div>
</template>
