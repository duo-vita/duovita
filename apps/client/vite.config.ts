import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';
import { VitePWA } from 'vite-plugin-pwa';

/**
 * Vite + Vitest + PWA configuration.
 * The dev proxy forwards the approved API (`/api`) and SignalR hub (`/hubs`) to the local backend.
 * Override the target with VITE_API_PROXY_TARGET.
 */
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const proxyTarget = env.VITE_API_PROXY_TARGET ?? 'http://localhost:56932';
  // Same-origin /api and /hubs forwarding keeps the HttpOnly session cookie valid in dev and
  // in `vite preview` (used by the opt-in live smoke e2e against the Compose stack).
  const proxy = {
    '/api': { target: proxyTarget, changeOrigin: false },
    '/hubs': { target: proxyTarget, changeOrigin: false, ws: true }
  };

  return {
    plugins: [
      react(),
      tailwindcss(),
      VitePWA({
        registerType: 'autoUpdate',
        injectRegister: 'auto',
        includeAssets: ['favicon.svg', 'icons/*.svg'],
        manifest: {
          id: '/',
          name: 'DuoVita',
          short_name: 'DuoVita',
          description: 'Совместная мини-жизнь для двоих. Shared miniature life for two.',
          lang: 'ru',
          dir: 'ltr',
          start_url: '/',
          scope: '/',
          display: 'standalone',
          background_color: '#faf7f2',
          theme_color: '#8a5a44',
          icons: [
            {
              src: '/icons/icon.svg',
              sizes: 'any',
              type: 'image/svg+xml',
              purpose: 'any'
            },
            {
              src: '/icons/icon-maskable.svg',
              sizes: 'any',
              type: 'image/svg+xml',
              purpose: 'maskable'
            }
          ]
        },
        workbox: {
          globPatterns: ['**/*.{js,css,html,svg,woff2}'],
          // Shell only: no API responses, and the 1.2 MB Phaser chunk stays network-only
          // so the offline shell stays small. The game reports an unavailable state offline.
          globIgnores: ['**/api/**', '**/hubs/**', '**/assets/createGame-*.js'],
          maximumFileSizeToCacheInBytes: 4 * 1024 * 1024,
          navigateFallback: '/index.html',
          navigateFallbackDenylist: [/^\/api\//, /^\/hubs\//],
          // The app shell only. Private API responses are never cached: explicit NetworkOnly rules.
          runtimeCaching: [
            {
              urlPattern: ({ url }) =>
                url.pathname.startsWith('/api/') || url.pathname.startsWith('/hubs/'),
              handler: 'NetworkOnly'
            }
          ]
        },
        devOptions: { enabled: false }
      })
    ],
    server: {
      port: 5173,
      strictPort: true,
      proxy
    },
    preview: { port: 4173, strictPort: true, proxy },
    build: {
      target: 'es2022',
      // No production source maps: keeps the Workbox shell and the Capacitor asset copy small.
      sourcemap: false
    },
    test: {
      environment: 'jsdom',
      globals: true,
      setupFiles: ['./src/test/setup.ts'],
      include: ['src/**/*.test.{ts,tsx}'],
      css: false,
      restoreMocks: true
    }
  };
});
