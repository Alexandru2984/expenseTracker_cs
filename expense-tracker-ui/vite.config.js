import { createServer, defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { execFileSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'

function buildRevisionPlugin() {
  return {
    name: 'record-build-revision',
    generateBundle() {
      let revision = process.env.BUILD_REVISION
      if (!revision) {
        try { revision = execFileSync('git', ['rev-parse', 'HEAD'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim() }
        catch { revision = 'unknown' }
      }
      this.emitFile({ type: 'asset', fileName: 'build-revision.txt', source: `${revision}\n` })
    }
  }
}

/**
 * Writes the public pages into their HTML files, so they are readable without JavaScript, and adds the script
 * that must run before the first paint. The CSP allows no inline script, so that one is a separate hashed file.
 */
function publicPagesPlugin() {
  const boot = readFileSync(new URL('./src/boot.js', import.meta.url), 'utf8')
  const bootFile = `assets/boot-${createHash('sha256').update(boot).digest('hex').slice(0, 10)}.js`
  // Only the markup is rendered here. The API client needs a browser and is never called.
  const withoutApi = { name: 'without-api', enforce: 'pre', resolveId: id => id.endsWith('/api.js') ? '\0api' : null, load: id => id === '\0api' ? 'export const authApi = {}' : null }
  let pages
  return {
    name: 'public-pages', apply: 'build',
    async buildStart() {
      const server = await createServer({ configFile: false, plugins: [withoutApi, vue()], server: { middlewareMode: true, hmr: false, ws: false }, optimizeDeps: { noDiscovery: true }, appType: 'custom', logLevel: 'error' })
      try { pages = await (await server.ssrLoadModule('/src/prerender.js')).pages() }
      finally { await server.close() }
    },
    generateBundle() { this.emitFile({ type: 'asset', fileName: bootFile, source: boot }) },
    transformIndexHtml: {
      order: 'post',
      handler(html, { path }) {
        const page = pages[path]
        if (!page?.html.includes('<h1') || !html.includes('<div id="app"></div>')) throw new Error(`The public page ${path} could not be written`)
        const facts = page.graph ? `    <script type="application/ld+json">${JSON.stringify({ '@context': 'https://schema.org', '@graph': page.graph }).replaceAll('<', '\\u003c')}</script>\n` : ''
        return html
          .replace('<div id="app"></div>', () => `<div id="app">${page.html}</div>`)
          .replace('</head>', () => `  <script src="/${bootFile}"></script>\n${facts}  </head>`)
      }
    }
  }
}

// Production CSP is delivered by nginx. Cloudflare reads its per-response
// nonce from that HTTP header when adding JavaScript Detections.
export default defineConfig({
  plugins: [vue(), publicPagesPlugin(), buildRevisionPlugin()],
  build: { rollupOptions: { input: ['index.html', 'calculator-abonamente/index.html', 'buget-50-30-20/index.html', 'demo/index.html', '404.html'] } },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5000',
        changeOrigin: true
      }
    }
  }
})
