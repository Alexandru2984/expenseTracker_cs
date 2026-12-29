<script setup>
import { isEmailCode } from '../emailCode'
import { ref, onMounted, computed } from 'vue'
import FinanceIntegrationPanel from './FinanceIntegrationPanel.vue'
import SessionPanel from './SessionPanel.vue'
import NotificationPanel from './NotificationPanel.vue'
import MfaPanel from './MfaPanel.vue'
import PasskeyPanel from './PasskeyPanel.vue'
import AccountDataPanel from './AccountDataPanel.vue'
import BaseDialog from './BaseDialog.vue'
import SecurityActivity from './SecurityActivity.vue'
import { useCooldown } from '../useCooldown.js'
import { accountApi, authApi } from '../api.js'
import { ShieldCheck, ShieldAlert, LogOut } from 'lucide-vue-next'

const emit = defineEmits(['close', 'logout', 'toast'])

const account = ref(null)
const loading = ref(true)
const sessionRevision = ref(0), credentialRevision = ref(0)
// Devices and security activity are loaded again after anything that affects access.
function accessChanged() { sessionRevision.value++; return load() }
// A new password or address also revokes the Finance tokens.
function credentialsChanged() { credentialRevision.value++; return accessChanged() }

// change password
const currentPassword = ref('')
const newPassword = ref('')
const passwordCode = ref('')
const pwBusy = ref(false)

// change email
const newEmail = ref('')
const emailPassword = ref('')
const emailProof = ref('')
const emailBusy = ref(false)
const code = ref('')
const currentEmailCode = ref('')
const cooldown = useCooldown()
const retrySeconds = cooldown.remaining
const pendingCodeValid = computed(() => account.value?.pendingEmailExpiresAt
  && new Date(account.value.pendingEmailExpiresAt).getTime() > cooldown.now.value)

const logoutBusy = ref(false)

async function load() {
  try {
    const res = await accountApi.get()
    account.value = res.data
    cooldown.start(res.data.emailRetryAfterSeconds)
    if (res.data.pendingEmail) newEmail.value = res.data.pendingEmail
  } catch { /* handled globally */ }
  finally { loading.value = false }
}
onMounted(load)

// Sensitive changes need a fresh code when MFA is on.
function mfaCode(field) { return account.value?.mfaEnabled ? { code: field.value.trim() } : {} }

function err(e, fallback) {
  return e.response?.data?.detail ?? e.response?.data?.title ?? fallback
}

async function submitPassword() {
  if (pwBusy.value) return
  if (newPassword.value.length < 10) { emit('toast', 'Parola nouă: minim 10 caractere.'); return }
  pwBusy.value = true
  try {
    await accountApi.changePassword({ currentPassword: currentPassword.value, newPassword: newPassword.value, ...mfaCode(passwordCode) })
    passwordCode.value = ''
    currentPassword.value = ''
    newPassword.value = ''
    code.value = ''
    await credentialsChanged()
    emit('toast', 'Parola a fost schimbată.', 'success')
  } catch (e) {
    emit('toast', err(e, 'Eroare la schimbarea parolei.'))
  } finally {
    pwBusy.value = false
  }
}

async function submitEmail() {
  if (emailBusy.value || retrySeconds.value > 0) return
  if (!newEmail.value.trim()) { emit('toast', 'Introdu o adresă de email.'); return }
  emailBusy.value = true
  try {
    const response = await accountApi.changeEmail({ email: newEmail.value.trim(), currentPassword: emailPassword.value, ...mfaCode(emailProof) })
    emailProof.value = ''
    emailPassword.value = ''
    cooldown.start(response.data.retryAfterSeconds)
    code.value = ''
    emit('toast', 'Cod trimis. Emailul curent rămâne valabil până la confirmare.', 'success')
    await load()
  } catch (e) {
    if (e.response?.status === 429) cooldown.start(e.response.headers?.['retry-after'] ?? 60)
    emit('toast', err(e, 'Eroare la schimbarea emailului.'))
  } finally {
    emailBusy.value = false
  }
}

async function confirmEmail() {
  if (emailBusy.value) return
  if (!isEmailCode(code.value)) { emit('toast', 'Codul are 10 caractere.'); return }
  emailBusy.value = true
  try {
    await accountApi.confirmEmailChange({ code: code.value.trim() })
    code.value = ''
    newEmail.value = ''
    emit('toast', 'Email confirmat. Celelalte sesiuni și tokenurile Finance au fost revocate.', 'success')
    await credentialsChanged()
  } catch (e) {
    emit('toast', err(e, 'Cod invalid.'))
  } finally {
    emailBusy.value = false
  }
}

async function cancelEmail() {
  if (emailBusy.value) return
  emailBusy.value = true
  try {
    await accountApi.cancelEmailChange()
    code.value = ''; newEmail.value = ''; emailPassword.value = ''
    await load()
    emit('toast', 'Cerere anulată. Adresa curentă a fost păstrată.', 'success')
  } catch (e) { emit('toast', err(e, 'Cererea nu a putut fi anulată.')) }
  finally { emailBusy.value = false }
}

async function verifyCurrentEmail() {
  if (emailBusy.value) return
  emailBusy.value = true
  try {
    await authApi.verifyEmail({ username: account.value.username, code: currentEmailCode.value.trim() })
    currentEmailCode.value = ''; await load()
    emit('toast', 'Adresa curentă a fost verificată.', 'success')
  } catch (e) { emit('toast', err(e, 'Cod invalid.')) }
  finally { emailBusy.value = false }
}

async function doLogoutAll() {
  if (logoutBusy.value) return
  logoutBusy.value = true
  try {
    await accountApi.logoutAll()
    emit('logout')
  } catch (e) {
    emit('toast', err(e, 'Eroare.'))
  } finally {
    logoutBusy.value = false
  }
}

const inputCls = 'field'
</script>

<template>
  <BaseDialog title="Setări cont" @close="emit('close')">
        <div v-if="loading" class="py-8 text-center text-sm text-muted">Se încarcă…</div>

        <div v-else-if="account" class="space-y-7 pb-2">
          <!-- Account summary -->
          <div class="rounded-lg bg-soft p-4">
            <p class="text-lg font-bold">{{ account.username }}</p>
            <div class="flex flex-wrap items-center gap-2 mt-2 text-sm">
              <span class="min-w-0 break-all text-sm text-muted">{{ account.email ?? 'fără email' }}</span>
              <span v-if="account.email && account.emailVerified" class="inline-flex items-center gap-1 py-0.5 text-good font-semibold">
                <ShieldCheck :size="12" /> Verificat
              </span>
              <span v-else-if="account.email" class="inline-flex items-center gap-1 py-0.5 text-warn font-semibold">
                <ShieldAlert :size="12" /> Neverificat
              </span>
            </div>
          </div>

          <!-- Change password -->
          <form @submit.prevent="submitPassword" class="settings-section">
            <h3>Schimbă parola</h3>
            <label class="label">Parola curentă<input v-model="currentPassword" type="password" autocomplete="current-password" aria-label="Parola curentă pentru schimbarea parolei" required :class="inputCls" /></label>
            <label class="label">Parolă nouă (minim 10 caractere)<input v-model="newPassword" type="password" autocomplete="new-password" aria-label="Parola nouă" required minlength="10" maxlength="100" :class="inputCls" /></label>
            <label v-if="account.mfaEnabled" class="label">Cod MFA sau de recuperare<input v-model="passwordCode" autocomplete="one-time-code" aria-label="Cod MFA pentru schimbarea parolei" required maxlength="30" :class="inputCls" /></label>
            <button type="submit" :disabled="pwBusy" class="btn w-full">
              {{ pwBusy ? 'Se salvează…' : 'Schimbă parola' }}
            </button>
          </form>

          <!-- Change email -->
          <form @submit.prevent="submitEmail" class="settings-section">
            <h3>Schimbă emailul</h3>
            <p class="text-sm text-muted">Adresa curentă rămâne valabilă până când confirmi noua adresă. Poți anula oricând cererea.</p>
            <label class="label">Noua adresă de email<input v-model="newEmail" type="email" autocomplete="email" required maxlength="256" placeholder="adresa@email.com" :class="inputCls" :disabled="emailBusy" /></label>
            <label class="label">Parola pentru schimbarea emailului<input v-model="emailPassword" type="password" autocomplete="current-password" required maxlength="128" :class="inputCls" :disabled="emailBusy" /></label>
            <label v-if="account.mfaEnabled" class="label">Cod MFA sau de recuperare<input v-model="emailProof" autocomplete="one-time-code" aria-label="Cod MFA pentru schimbarea emailului" required maxlength="30" :class="inputCls" :disabled="emailBusy" /></label>
            <button type="submit" :disabled="emailBusy || retrySeconds > 0" class="btn-line w-full">
              {{ emailBusy ? 'Se procesează…' : retrySeconds > 0 ? `Cod nou disponibil în ${retrySeconds}s` : account.pendingEmail ? 'Retrimite codul' : 'Trimite codul' }}
            </button>
          </form>

          <form v-if="account.pendingEmail" @submit.prevent="confirmEmail" class="space-y-3 rounded-lg border border-line p-4" aria-labelledby="pending-email-title">
            <h3 id="pending-email-title">Confirmă noua adresă</h3>
            <p class="break-all text-sm text-muted">{{ account.pendingEmail }}</p>
            <p class="text-sm text-muted">{{ pendingCodeValid ? 'Introdu codul primit la noua adresă. Este valabil o oră.' : 'Codul a expirat sau nu mai este valabil. Cere unul nou folosind parola.' }}</p>
            <input v-model="code" aria-label="Codul pentru noua adresă de email" autocomplete="one-time-code" autocapitalize="characters" spellcheck="false" maxlength="16" required placeholder="ABCDE-12345" :disabled="emailBusy || !pendingCodeValid" :class="[inputCls, 'text-center uppercase tracking-widest']" />
            <button type="submit" :disabled="emailBusy || !pendingCodeValid" class="btn w-full">Confirmă noul email</button>
            <button type="button" @click="cancelEmail" :disabled="emailBusy" class="link">Anulează schimbarea emailului</button>
          </form>

          <form v-if="account.email && !account.emailVerified" @submit.prevent="verifyCurrentEmail" class="space-y-3">
            <p class="text-sm text-warn font-semibold">Adresa curentă nu este încă verificată.</p>
            <input v-model="currentEmailCode" aria-label="Codul pentru adresa curentă" autocomplete="one-time-code" autocapitalize="characters" spellcheck="false" maxlength="16" required :class="inputCls" />
            <button :disabled="emailBusy" class="link">Verifică adresa curentă</button>
          </form>

          <MfaPanel @toast="(...args) => emit('toast', ...args)" @changed="accessChanged" />
          <PasskeyPanel :mfa-enabled="!!account.mfaEnabled" @toast="(...args) => emit('toast', ...args)" @changed="sessionRevision++" />
          <NotificationPanel :email="account.email ?? ''" :verified="account.emailVerified" @toast="(...args) => emit('toast', ...args)" />
          <FinanceIntegrationPanel :key="credentialRevision" :mfa-enabled="!!account.mfaEnabled" @changed="sessionRevision++" @toast="(...args) => emit('toast', ...args)" />
          <SessionPanel :key="sessionRevision" @toast="(...args) => emit('toast', ...args)" @logout="emit('logout')" />
          <SecurityActivity :key="`activity-${sessionRevision}`" />

          <AccountDataPanel @toast="(...args) => emit('toast', ...args)" />

          <!-- Logout everywhere -->
          <div class="pt-2">
            <button @click="doLogoutAll" :disabled="logoutBusy" class="btn-line !text-bad w-full">
              <LogOut :size="16" /> Deconectează toate dispozitivele
            </button>
          </div>
        </div>
  </BaseDialog>
</template>
