// Offline shell. /api is never cached and never intercepted: private data stays out of Cache Storage.
// Pages are network-first with the last good copy as fallback. Files under /assets carry a hash in
// their name, so they are served from the cache and dropped once no page refers to them any more.
const PAGES = 'et-pages-v2', ASSETS = 'et-assets-v2', KEPT_ASSETS = 40

self.addEventListener('install', event => {
  event.waitUntil(refreshPage().catch(() => { /* The first visit online fills it. */ }).then(() => self.skipWaiting()))
})
self.addEventListener('activate', event => {
  event.waitUntil(caches.keys()
    .then(keys => Promise.all(keys.filter(key => key !== PAGES && key !== ASSETS).map(key => caches.delete(key))))
    .then(() => self.clients.claim()))
})

// The page is stored under one key: query strings and hashes select a screen, not another document.
async function refreshPage() { return keepPage(await fetch('/', { cache: 'no-cache' })) }
async function keepPage(response) {
  if (response.ok && response.type === 'basic' && !response.redirected && response.headers.get('content-type')?.includes('text/html'))
    await (await caches.open(PAGES)).put('/', response.clone())
  return response
}
async function page(request) {
  try { return new URL(request.url).pathname === '/' ? await keepPage(await fetch(request)) : await fetch(request) }
  catch { return await caches.match('/', { cacheName: PAGES }) ?? Response.error() }
}
async function asset(request) {
  const cache = await caches.open(ASSETS), cached = await cache.match(request)
  if (cached) return cached
  const response = await fetch(request)
  if (response.ok && response.type === 'basic') {
    await cache.put(request, response.clone())
    const keys = await cache.keys()
    await Promise.all(keys.slice(0, Math.max(keys.length - KEPT_ASSETS, 0)).map(key => cache.delete(key)))
  }
  return response
}

self.addEventListener('fetch', event => {
  const { request } = event, url = new URL(request.url)
  if (request.method !== 'GET' || url.origin !== location.origin || url.pathname.startsWith('/api')) return
  if (request.mode === 'navigate') event.respondWith(page(request))
  else if (url.pathname.startsWith('/assets/')) event.respondWith(asset(request))
})
