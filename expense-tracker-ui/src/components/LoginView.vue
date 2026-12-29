<script setup>
import { isEmailCode } from '../emailCode'
import { ref, computed, nextTick, onMounted, onUnmounted } from 'vue'
import { KeyRound } from 'lucide-vue-next'
import { authApi } from '../api.js'
import { useCooldown } from '../useCooldown.js'
import { passkeyProblem, passkeysSupported, usePasskey } from '../lib/passkeys.js'

const emit = defineEmits(['login'])
defineExpose({ register: () => { go('register'); nextTick(() => document.getElementById('login-username')?.focus()) } })

// 'login' | 'register' | 'verify' | 'forgot' | 'reset'
const mode = ref('login')

const username = ref('')
const email = ref('')
const password = ref('')
const code = ref('')
const newPassword = ref('')
const mfaChallenge = ref(''), mfaCode = ref(''), recoveryMode = ref(false)

const verifyUsername = ref('') // account awaiting email verification
const resetEmail = ref('')     // account awaiting password reset

const error = ref('')
const info = ref('')
const loading = ref(false)
const cooldown = useCooldown()
const retrySeconds = cooldown.remaining

const titles = {
  login: 'Intră în cont',
  register: 'Cont nou',
  verify: 'Verifică adresa de email',
  forgot: 'Resetează parola',
  reset: 'Alege o parolă nouă',
  mfa: 'Verificare în doi pași'
}
const title = computed(() => titles[mode.value])

function go(next) {
  if (loading.value) return
  if (mode.value === 'mfa' && mfaChallenge.value) authApi.cancelMfa({ challengeToken: mfaChallenge.value }).catch(() => {})
  error.value = ''
  info.value = ''
  mode.value = next
  if (next !== 'mfa') { mfaChallenge.value = ''; mfaCode.value = ''; recoveryMode.value = false }
}

async function submit() {
  if (loading.value) return
  error.value = ''
  info.value = ''
  loading.value = true
  try {
    if (mode.value === 'login') return await doLogin()
    if (mode.value === 'register') return await doRegister()
    if (mode.value === 'verify') return await doVerify()
    if (mode.value === 'forgot') return await doForgot()
    if (mode.value === 'reset') return await doReset()
    if (mode.value === 'mfa') {
      const response = await authApi.mfaLogin({ challengeToken: mfaChallenge.value, code: mfaCode.value.trim() })
      mfaCode.value = ''; mfaChallenge.value = ''
      emit('login', response.data)
    }
  } catch (e) {
    error.value = apiError(e)
    if (mode.value === 'mfa' && e.response?.data?.code === 'mfa_restart_required') {
      mode.value = 'login'; mfaChallenge.value = ''; mfaCode.value = ''; password.value = ''
    }
  } finally {
    loading.value = false
  }
}

// Optional: the button is there for whoever has added a passkey in the settings.
const passkeys = ref(false)
let prompt
onMounted(() => { passkeys.value = passkeysSupported() })
onUnmounted(() => prompt?.abort())
async function signInWithPasskey() {
  if (loading.value) return
  error.value = ''; info.value = ''; loading.value = true; prompt = new AbortController()
  try {
    const { data } = await authApi.passkeyOptions()
    const credential = await usePasskey(data.publicKey, prompt.signal)
    const response = await authApi.passkeyLogin({ id: data.id, credential })
    emit('login', response.data)
  } catch (e) { error.value = passkeyProblem(e) ?? apiError(e) }
  finally { loading.value = false }
}

function apiError(e) {
  return e.response?.data?.detail ?? e.response?.data?.title ?? 'A apărut o eroare. Încearcă din nou.'
}

async function doLogin() {
  if (!username.value.trim() || !password.value) {
    error.value = 'Completează username și parolă.'
    return
  }
  try {
    const res = await authApi.login({ username: username.value.trim(), password: password.value })
    if (res.data.requiresTwoFactor) {
      password.value = ''; mfaChallenge.value = res.data.challengeToken; mfaCode.value = ''
      recoveryMode.value = false; mode.value = 'mfa'
      info.value = 'Introdu codul curent din autentificator. Verificarea este valabilă cinci minute.'
      return
    }
    emit('login', res.data)
  } catch (e) {
    // Account exists but email not verified → jump to the verify screen.
    if (e.response?.status === 403 && e.response.data?.emailVerificationRequired) {
      verifyUsername.value = e.response.data.username ?? username.value.trim()
      code.value = ''
      info.value = 'Contul nu este verificat. Introdu codul primit pe email sau cere unul nou.'
      mode.value = 'verify'
      return
    }
    throw e
  }
}

async function doRegister() {
  if (!username.value.trim() || !email.value.trim() || !password.value) {
    error.value = 'Completează toate câmpurile.'
    return
  }
  if (password.value.length < 10) {
    error.value = 'Parola trebuie să aibă minim 10 caractere.'
    return
  }
  const res = await authApi.register({
    username: username.value.trim(),
    email: email.value.trim(),
    password: password.value
  })
  verifyUsername.value = res.data.username ?? username.value.trim()
  cooldown.start(res.data.retryAfterSeconds ?? 60)
  code.value = ''
  info.value = res.data.message ?? 'Verifică emailul pentru a continua.'
  mode.value = 'verify'
}

async function doVerify() {
  if (!isEmailCode(code.value)) {
    error.value = 'Codul are 10 caractere.'
    return
  }
  const res = await authApi.verifyEmail({ username: verifyUsername.value, code: code.value.trim() })
  emit('login', res.data)
}

async function resend() {
  if (loading.value || retrySeconds.value > 0) return
  error.value = ''
  info.value = ''
  loading.value = true
  try {
    const response = await authApi.resendCode({ username: verifyUsername.value })
    cooldown.start(response.data.retryAfterSeconds ?? 60)
    info.value = response.data.message ?? 'Dacă există un cont neverificat, vei primi un cod.'
  } catch (e) {
    error.value = apiError(e)
  } finally {
    loading.value = false
  }
}

async function doForgot() {
  if (!email.value.trim()) {
    error.value = 'Introdu adresa de email.'
    return
  }
  const response = await authApi.forgotPassword({ email: email.value.trim() })
  cooldown.start(response.data.retryAfterSeconds ?? 60)
  resetEmail.value = email.value.trim()
  code.value = ''
  newPassword.value = ''
  info.value = response.data.message ?? 'Dacă există un cont cu acest email, vei primi un cod.'
  mode.value = 'reset'
}

async function doReset() {
  if (!isEmailCode(code.value)) {
    error.value = 'Codul are 10 caractere.'
    return
  }
  if (newPassword.value.length < 10) {
    error.value = 'Parola trebuie să aibă minim 10 caractere.'
    return
  }
  await authApi.resetPassword({
    email: resetEmail.value,
    code: code.value.trim(),
    newPassword: newPassword.value
  })
  password.value = ''
  newPassword.value = ''
  info.value = 'Parola a fost resetată. Acum te poți conecta.'
  mode.value = 'login'
}

const submitLabel = computed(() => {
  if (loading.value) return 'Se procesează…'
  return {
    login: 'Conectare',
    register: 'Creează cont',
    verify: 'Verifică și intră',
    forgot: 'Trimite codul',
    reset: 'Resetează parola',
    mfa: 'Verifică MFA și intră'
  }[mode.value]
})
</script>

<template>
  <section aria-labelledby="login-title" class="rounded-xl border-2 border-ink bg-bg p-5 sm:p-7">
    <h2 id="login-title">{{ title }}</h2>
    <p v-if="error" role="alert" class="notice-bad mt-4">{{ error }}</p>
    <p v-if="info" role="status" class="notice mt-4">{{ info }}</p>

    <form class="space-y-4 mt-5" @submit.prevent="submit">
      <template v-if="mode === 'mfa'">
        <label for="login-mfa-code" class="label">{{ recoveryMode ? 'Cod de recuperare' : 'Cod din autentificator' }}</label>
        <input id="login-mfa-code" v-model="mfaCode" :disabled="loading" required :maxlength="recoveryMode ? 30 : 6" :pattern="recoveryMode ? undefined : '[0-9]{6}'" :inputmode="recoveryMode ? 'text' : 'numeric'" autocomplete="one-time-code" autocapitalize="off" spellcheck="false" class="field text-center" />
        <button type="button" class="link" :disabled="loading" @click="recoveryMode = !recoveryMode; mfaCode = ''">{{ recoveryMode ? 'Folosește aplicația de autentificare' : 'Folosește un cod de recuperare' }}</button>
        <p class="hint">Codurile de recuperare sunt de unică folosință. Dacă ai folosit deja codul din aplicație, așteaptă următorul cod.</p>
      </template>
      <div v-if="mode === 'login' || mode === 'register'">
        <label for="login-username" class="label">Username</label>
        <input id="login-username" v-model="username" :disabled="loading" required maxlength="50" type="text" autocomplete="username" autocapitalize="off" spellcheck="false" class="field mt-1.5" />
      </div>
      <div v-if="mode === 'register' || mode === 'forgot'">
        <label for="login-email" class="label">Email</label>
        <input id="login-email" v-model="email" :disabled="loading" required maxlength="256" type="email" autocomplete="email" class="field mt-1.5" />
      </div>
      <p v-if="mode === 'verify'" class="text-sm">Cont: <strong>{{ verifyUsername }}</strong></p>
      <p v-if="mode === 'reset'" class="text-sm">Email: <strong>{{ resetEmail }}</strong></p>
      <div v-if="mode === 'verify' || mode === 'reset'">
        <label for="login-code" class="label">Codul din email</label>
        <input id="login-code" v-model="code" :disabled="loading" required autocapitalize="characters" spellcheck="false" maxlength="16" autocomplete="one-time-code" placeholder="ABCDE-12345" class="field mt-1.5 text-center uppercase" />
      </div>
      <div v-if="mode === 'login' || mode === 'register'">
        <label for="login-password" class="label">Parolă</label>
        <input id="login-password" v-model="password" :disabled="loading" required maxlength="128" type="password" :autocomplete="mode === 'register' ? 'new-password' : 'current-password'" :aria-describedby="mode === 'register' ? 'login-password-help' : undefined" class="field mt-1.5" />
        <p v-if="mode === 'register'" id="login-password-help" class="hint mt-1.5">Minim 10 caractere. Trei cuvinte fără legătură sunt mai bune decât unul complicat.</p>
      </div>
      <div v-if="mode === 'reset'">
        <label for="login-new-password" class="label">Parolă nouă</label>
        <input id="login-new-password" v-model="newPassword" :disabled="loading" required minlength="10" maxlength="100" type="password" autocomplete="new-password" aria-describedby="login-new-password-help" class="field mt-1.5" />
        <p id="login-new-password-help" class="hint mt-1.5">Minim 10 caractere.</p>
      </div>
      <button type="submit" class="btn w-full" :disabled="loading">{{ submitLabel }}</button>
    </form>
    <button v-if="passkeys && mode === 'login'" type="button" class="btn-line w-full mt-3" :disabled="loading" @click="signInWithPasskey"><KeyRound :size="17" aria-hidden="true" /> Intră cu o cheie de acces</button>

    <div class="mt-3 flex flex-wrap gap-x-6">
      <template v-if="mode === 'login'">
        <button type="button" class="link" @click="go('register')">Prima dată? Creează un cont</button>
        <button type="button" class="link" @click="go('forgot')">Ai uitat parola?</button>
      </template>
      <button v-else-if="mode === 'register'" type="button" class="link" @click="go('login')">Ai deja cont? Conectează-te</button>
      <template v-else>
        <button v-if="mode === 'verify'" type="button" class="link" :disabled="loading || retrySeconds > 0" @click="resend">{{ retrySeconds > 0 ? `Retrimite codul în ${retrySeconds}s` : 'Retrimite codul' }}</button>
        <button type="button" class="link" @click="go('login')">Înapoi la conectare</button>
      </template>
    </div>
  </section>
</template>
