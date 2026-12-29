// The API speaks JSON with base64url text; the browser wants bytes. The built-in converters
// (parseCreationOptionsFromJSON, toJSON) are missing in browsers that are still in use.
const bytes = text => Uint8Array.from(atob(text.replaceAll('-', '+').replaceAll('_', '/')), c => c.charCodeAt(0))
const text = buffer => btoa(String.fromCharCode(...new Uint8Array(buffer))).replaceAll('+', '-').replaceAll('/', '_').replace(/=+$/, '')
const known = list => (list ?? []).map(item => ({ ...item, id: bytes(item.id) }))

export const passkeysSupported = () => typeof window.PublicKeyCredential === 'function' && !!navigator.credentials?.create

export async function createPasskey(options, signal) {
  const publicKey = { ...options, challenge: bytes(options.challenge), user: { ...options.user, id: bytes(options.user.id) }, excludeCredentials: known(options.excludeCredentials) }
  const credential = await navigator.credentials.create({ publicKey, signal })
  const { clientDataJSON, attestationObject } = credential.response
  return answer(credential, { clientDataJSON: text(clientDataJSON), attestationObject: text(attestationObject), transports: credential.response.getTransports?.() ?? [] })
}

export async function usePasskey(options, signal) {
  const publicKey = { ...options, challenge: bytes(options.challenge), allowCredentials: known(options.allowCredentials) }
  const credential = await navigator.credentials.get({ publicKey, signal })
  const { clientDataJSON, authenticatorData, signature, userHandle } = credential.response
  return answer(credential, { clientDataJSON: text(clientDataJSON), authenticatorData: text(authenticatorData), signature: text(signature), userHandle: userHandle ? text(userHandle) : null })
}

const answer = (credential, response) => ({ id: credential.id, rawId: text(credential.rawId), type: credential.type, response, clientExtensionResults: {} })

/** What to say about an error of the browser itself, or null when the error came from the API. */
export function passkeyProblem(error) {
  if (error?.response || error?.isAxiosError) return null
  switch (error?.name) {
    case 'NotAllowedError': return 'Ai renunțat sau a expirat timpul. Poți încerca din nou.'
    case 'InvalidStateError': return 'Dispozitivul are deja o cheie de acces pentru contul tău.'
    case 'AbortError': return ''
    case 'SecurityError': case 'NotSupportedError': return 'Browserul nu poate folosi chei de acces aici. Parola funcționează în continuare.'
    default: return null
  }
}
