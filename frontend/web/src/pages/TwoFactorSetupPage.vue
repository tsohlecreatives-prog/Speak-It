<script setup lang="ts">
/**
 * Two-step sign-in with an authenticator app (Google Authenticator or any TOTP app).
 * Staff must turn it on (ADR 0011); adults and parents may (account page → Sign-in security). Children never see it.
 * Off: scan the QR code (or type the key), confirm with a code, then save the recovery codes, which are shown once.
 * On: count of recovery codes left, new codes, and (not for staff) turn it off with a code or a recovery code.
 */
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { toDataURL } from 'qrcode'
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'

import { api } from '@/api'
import { invalidateSession, useSession } from '@/api/session'
import FormAlert from '@/components/FormAlert.vue'
import FormField from '@/components/FormField.vue'
import SubmitButton from '@/components/SubmitButton.vue'
import BaseButton from '@/components/ui/BaseButton.vue'
import BaseCard from '@/components/ui/BaseCard.vue'
import BaseCheckbox from '@/components/ui/BaseCheckbox.vue'
import ErrorState from '@/components/ui/ErrorState.vue'
import SkeletonBlock from '@/components/ui/SkeletonBlock.vue'
import { useForm } from '@/composables/useForm'

const router = useRouter()
const queryClient = useQueryClient()
const session = useSession()
const form = useForm()
const offForm = useForm()
const code = ref('')
const offCode = ref('')
const recoveryCodes = ref<string[]>([])
const saved = ref(false)
const qr = ref('')
const turnedOff = ref(false)

const isStaff = computed(() => session.data.value?.user.kind === 'Staff')

const status = useQuery({
  queryKey: ['two-factor'],
  queryFn: async () => {
    const { data, response } = await api.client.GET('/api/v1/auth/two-factor')
    if (!data) throw new Error(`HTTP ${response.status}`)
    return data
  },
})

watch(
  () => status.data.value?.authenticatorUri,
  async (uri) => {
    qr.value = uri ? await toDataURL(uri, { margin: 1, width: 200 }) : ''
  },
  { immediate: true },
)

const recoveryText = computed(() => recoveryCodes.value.join('\n'))

async function enable(): Promise<void> {
  let codes: string[] = []
  const ok = await form.run(async () => {
    const result = await api.client.POST('/api/v1/auth/two-factor/enable', { body: { code: code.value } })
    codes = result.data?.recoveryCodes ?? []
    return result
  })
  if (ok) {
    turnedOff.value = false
    recoveryCodes.value = codes
    code.value = ''
    await invalidateSession(queryClient)
    await status.refetch()
  }
}

async function renewCodes(): Promise<void> {
  let codes: string[] = []
  const ok = await offForm.run(async () => {
    const result = await api.client.POST('/api/v1/auth/two-factor/recovery-codes')
    codes = result.data?.recoveryCodes ?? []
    return result
  })
  if (ok) {
    saved.value = false
    recoveryCodes.value = codes
    await status.refetch()
  }
}

/** Authenticator codes are digits; recovery codes contain letters or a dash. */
async function disable(): Promise<void> {
  const value = offCode.value.trim()
  const recovery = /[^\d\s]/.test(value)
  const body = { code: recovery ? null : value, recoveryCode: recovery ? value : null }
  const ok = await offForm.run(() => api.client.POST('/api/v1/auth/two-factor/disable', { body }))
  if (ok) {
    offCode.value = ''
    turnedOff.value = true
    await invalidateSession(queryClient)
    await status.refetch()
  }
}

function download(): void {
  const url = URL.createObjectURL(new Blob([recoveryText.value], { type: 'text/plain' }))
  const link = document.createElement('a')
  link.href = url
  link.download = 'recovery-codes.txt'
  link.click()
  URL.revokeObjectURL(url)
}

async function finish(): Promise<void> {
  if (isStaff.value) {
    await router.push({ name: 'dashboard' })
    return
  }
  recoveryCodes.value = []
}
</script>

<template>
  <div class="mx-auto flex max-w-xl flex-col gap-6">
    <h1 class="text-2xl font-semibold text-text">{{ $t('pages.twoFactorSetup.title') }}</h1>

    <BaseCard v-if="status.isPending.value"><SkeletonBlock :lines="4" /></BaseCard>
    <ErrorState v-else-if="status.isError.value" @retry="status.refetch()" />

    <BaseCard v-else-if="recoveryCodes.length" class="flex flex-col gap-4">
      <FormAlert tone="success">{{ $t('pages.twoFactorSetup.enabled') }}</FormAlert>
      <h2 class="text-lg font-semibold">{{ $t('pages.twoFactorSetup.recoveryTitle') }}</h2>
      <p class="text-muted">{{ $t('pages.twoFactorSetup.recoveryBody') }}</p>
      <ul
        class="grid grid-cols-2 gap-2 rounded-md bg-surface-muted p-4 font-mono"
        :aria-label="$t('pages.twoFactorSetup.recoveryTitle')"
      >
        <li v-for="item in recoveryCodes" :key="item">{{ item }}</li>
      </ul>
      <BaseButton variant="secondary" class="self-start" @click="download">{{
        $t('pages.twoFactorSetup.download')
      }}</BaseButton>
      <BaseCheckbox id="saved" v-model="saved" :label="$t('pages.twoFactorSetup.saved')" />
      <BaseButton :disabled="!saved" @click="finish">{{ $t('pages.twoFactorSetup.continue') }}</BaseButton>
    </BaseCard>

    <BaseCard v-else-if="status.data.value?.enabled" class="flex flex-col gap-5">
      <FormAlert tone="success">{{ $t('pages.twoFactorSetup.alreadyOn') }}</FormAlert>
      <FormAlert v-if="offForm.formError()">{{ offForm.formError() }}</FormAlert>
      <p>{{ $t('pages.twoFactorSetup.codesLeft', { count: status.data.value.recoveryCodesLeft }) }}</p>
      <BaseButton variant="secondary" class="self-start" @click="renewCodes">{{
        $t('pages.twoFactorSetup.newCodes')
      }}</BaseButton>

      <p v-if="isStaff" class="text-sm text-muted">{{ $t('pages.twoFactorSetup.staffKeep') }}</p>
      <form
        v-else
        class="flex flex-col gap-4 border-t border-border pt-5"
        novalidate
        @submit.prevent="disable"
      >
        <h2 class="text-lg font-semibold">{{ $t('pages.twoFactorSetup.offTitle') }}</h2>
        <p class="text-muted">{{ $t('pages.twoFactorSetup.offBody') }}</p>
        <FormField
          id="off-code"
          v-model="offCode"
          :label="$t('pages.twoFactorSetup.offCode')"
          autocomplete="one-time-code"
          :maxlength="20"
          required
          :errors="[...offForm.fieldErrors('code'), ...offForm.fieldErrors('recoveryCode')]"
        />
        <BaseButton
          type="submit"
          variant="danger"
          class="self-start"
          :loading="offForm.pending.value"
          :loading-label="$t('pages.twoFactorSetup.submitting')"
          >{{ $t('pages.twoFactorSetup.offSubmit') }}</BaseButton
        >
      </form>
      <BaseButton v-if="isStaff" class="self-start" @click="finish">{{
        $t('pages.twoFactorSetup.continue')
      }}</BaseButton>
    </BaseCard>

    <BaseCard v-else class="flex flex-col gap-5">
      <FormAlert v-if="turnedOff" tone="success">{{ $t('pages.twoFactorSetup.turnedOff') }}</FormAlert>
      <p class="text-muted">
        {{ isStaff ? $t('pages.twoFactorSetup.intro') : $t('pages.twoFactorSetup.introOptional') }}
      </p>
      <ol class="flex list-decimal flex-col gap-4 ps-5">
        <li>
          <p>{{ $t('pages.twoFactorSetup.step1') }}</p>
        </li>
        <li class="flex flex-col gap-3">
          <p>{{ $t('pages.twoFactorSetup.step2') }}</p>
          <img
            v-if="qr"
            :src="qr"
            :alt="$t('pages.twoFactorSetup.qrAlt')"
            width="200"
            height="200"
            class="rounded-md border border-border bg-white"
          />
          <p class="text-sm text-muted">{{ $t('pages.twoFactorSetup.keyInstead') }}</p>
          <code class="self-start rounded-md bg-surface-muted px-3 py-2 font-mono text-base tracking-wider">{{
            status.data.value?.sharedKey
          }}</code>
        </li>
        <li>
          <form class="flex flex-col gap-4" novalidate @submit.prevent="enable">
            <FormAlert v-if="form.formError()">{{ form.formError() }}</FormAlert>
            <FormField
              id="code"
              v-model="code"
              :label="$t('pages.twoFactorSetup.step3')"
              inputmode="numeric"
              autocomplete="one-time-code"
              :maxlength="7"
              required
              :errors="form.fieldErrors('code')"
            />
            <SubmitButton
              :pending="form.pending.value"
              :label="$t('pages.twoFactorSetup.submit')"
              :pending-label="$t('pages.twoFactorSetup.submitting')"
            />
          </form>
        </li>
      </ol>
    </BaseCard>
  </div>
</template>
