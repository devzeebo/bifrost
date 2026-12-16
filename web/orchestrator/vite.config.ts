import tailwindcss from '@tailwindcss/vite'
import { tanstackRouter } from '@tanstack/router-plugin/vite'
import react from '@vitejs/plugin-react'
import type { ProxyOptions } from 'vite'
import { defineConfig } from 'vitest/config'

const typeSchemaEntry = new URL('../../lib/type-schema/src/index.ts', import.meta.url).pathname

const proxyTo = (port: number, extra?: ProxyOptions): ProxyOptions => ({
  target: `http://127.0.0.1:${port}`,
  changeOrigin: true,
  ...extra,
})

const pathsTo = (paths: readonly string[], port: number): Record<string, ProxyOptions> =>
  Object.fromEntries(paths.map((path) => [path, proxyTo(port)]))

/** SPA routes + Vite internals — must not be forwarded to backends. */
const bypassSpa: NonNullable<ProxyOptions['bypass']> = (req) => {
  const path = (req.url ?? '').split('?')[0] ?? ''
  if (
    path === '/' ||
    path.startsWith('/@') ||
    path.startsWith('/src/') ||
    path.startsWith('/node_modules/') ||
    path.startsWith('/work-items') ||
    path.startsWith('/workflows') ||
    path.startsWith('/projects') ||
    path.startsWith('/secrets') ||
    path.startsWith('/skills') ||
    path.startsWith('/usage') ||
    /\.\w+$/.test(path)
  ) {
    return req.url
  }
}

export default defineConfig({
  resolve: {
    alias: {
      '@bifrost-ai/type-schema': typeSchemaEntry,
    },
  },
  plugins: [
    tanstackRouter({
      target: 'react',
      autoCodeSplitting: true,
      routesDirectory: './src/routes',
      generatedRouteTree: './src/routeTree.gen.ts',
      disableLogging: true,
    }),
    react(),
    tailwindcss(),
  ],
  server: {
    proxy: {
      // Non-orchestrator backends stay explicit (different ports).
      ...pathsTo(
        [
          '/create-capability',
          '/amend-capability-ask',
          '/amend-capability-criterion',
          '/amend-capability-eval',
          '/duplicate-capability-eval',
          '/retire-capability-eval',
          '/rename-capability',
          '/post-capability-chat-message',
          '/apply-capability-proposal',
          '/dismiss-capability-proposal',
          '/reread-capability-proposal',
          '/get-capability-chat',
          '/save-derived-skill',
          '/publish-skill',
          '/restore-capability-version',
          '/restore-skill-version',
          '/get-capability',
          '/list-capabilities',
          '/list-capability-versions',
          '/get-capability-version',
          '/compare-capability-versions',
          '/list-skill-versions',
          '/get-skill-version',
          '/compare-skill-versions',
          '/run-capability-eval',
          '/run-capability-suite',
          '/cancel-eval-suite-run',
          '/get-eval-case-run',
          '/get-eval-suite-run',
          '/list-eval-case-runs',
          '/get-capability-eval-outcomes',
        ],
        8082,
      ),
      ...pathsTo(['/get-work-item', '/list-work-items'], 8080),
      ...pathsTo(
        [
          '/create-attached-work-item',
          '/start-attached-workflow',
          '/cancel-attached-workflow-root',
          '/create-workflow',
          '/save-workflow',
          '/delete-workflow',
          '/get-workflow',
          '/list-workflows',
          '/list-workflow-versions',
          '/publish-workflow-version',
          '/sync-workflow',
          '/set-workflow-source',
        ],
        8083,
      ),
      ...pathsTo(
        [
          '/create-project',
          '/rename-project',
          '/change-project-description',
          '/archive-project',
          '/restore-project',
          '/link-repository',
          '/unlink-repository',
          '/get-project',
          '/list-projects',
          '/register-repository',
          '/update-repository',
          '/remove-repository',
          '/get-repository',
          '/list-repositories',
        ],
        8084,
      ),
      ...pathsTo(
        [
          '/create-secret',
          '/rename-secret',
          '/set-secret-value',
          '/delete-secret',
          '/get-secret',
          '/list-secrets',
          '/get-secrets-public-key',
        ],
        8085,
      ),
      // Quota needs an auth header inject; keep it explicit on orchestrator.
      '/get-virtual-key-quota': proxyTo(8081, {
        configure: (proxy) => {
          const server = proxy as unknown as {
            on: (
              event: 'proxyReq',
              listener: (proxyReq: { setHeader: (name: string, value: string) => void }) => void,
            ) => void
          }
          server.on('proxyReq', (proxyReq) => {
            const env = (globalThis as { process?: { env?: Record<string, string | undefined> } })
              .process?.env
            const token = env?.BIFROST_QUOTA_ACCESS_TOKEN
            if (token !== undefined && token.length > 0) {
              proxyReq.setHeader('Authorization', `Bearer ${token}`)
            }
          })
        },
      }),
      // Everything else that looks like an API goes to orchestrator (incl. WS log streams).
      '^/': proxyTo(8081, { bypass: bypassSpa, ws: true }),
    },
  },

  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test-setup.ts'],
    include: ['src/**/*.spec.ts', 'src/**/*.spec.tsx'],
  },
})
