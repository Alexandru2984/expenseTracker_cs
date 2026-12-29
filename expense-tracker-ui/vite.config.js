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
 * Writes the public page into index.html, so it is readable without JavaScript, and adds the script that
 * must run before the first paint. The CSP allows no inline script, so that one is a separate hashed file.
 */
function publicPagePlugin() {
  const boot = readFileSync(new URL('./src/boot.js', import.meta.url), 'utf8')
  const bootFile = `assets/boot-${createHash('sha256').update(boot).digest('hex').slice(0, 10)}.js`
  // Only the markup is rendered here. The API client needs a browser and is never called.
  const withoutApi = { name: 'without-api', enforce: 'pre', resolveId: id => id.endsWith('/api.js') ? '\0api' : null, load: id => id === '\0api' ? 'export const authApi = {}' : null }
  return {
    name: 'public-page', apply: 'build',
    generateBundle() { this.emitFile({ type: 'asset', fileName: bootFile, source: boot }) },
    transformIndexHtml: {
      order: 'post',
      async handler(html) {
        const server = await createServer({ configFile: false, plugins: [withoutApi, vue()], server: { middlewareMode: true, hmr: false, ws: false }, optimizeDeps: { noDiscovery: true }, appType: 'custom', logLevel: 'error' })
        try {
          const { landing, structuredData } = await server.ssrLoadModule('/src/prerender.js')
          const page = await landing()
          if (!html.includes('<div id="app"></div>') || !page.includes('<h1')) throw new Error('The public page could not be written into index.html')
          return html
            .replace('<div id="app"></div>', () => `<div id="app">${page}</div>`)
            .replace('</head>', () => `  <script src="/${bootFile}"></script>\n    <script type="application/ld+json">${JSON.stringify(structuredData).replaceAll('<', '\\u003c')}</script>\n  </head>`)
        } finally { await server.close() }
      }
    }
  }
}

// Production CSP is delivered by nginx. Cloudflare reads its per-response
// nonce from that HTTP header when adding JavaScript Detections.
export default defineConfig({
  plugins: [vue(), publicPagePlugin(), buildRevisionPlugin()],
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
