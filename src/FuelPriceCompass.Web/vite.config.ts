import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { fileURLToPath, URL } from 'node:url';

// Dev server proxies /api to the minimal API, so the browser only ever talks to one origin.
// In production Caddy does the same split (see deploy/Caddyfile).
export default defineConfig({
  // Public path of the build. '/' for a domain root; set FPC_BASE=/fuel/ when the bundle is served from a subfolder.
  base: process.env.FPC_BASE ?? '/',
  plugins: [react()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    port: 7100,
    strictPort: true,
    proxy: {
      '/api': {
        target: 'http://localhost:5080',
        changeOrigin: true,
      },
    },
  },
  preview: {
    port: 7100,
    strictPort: true,
  },
  build: {
    // Library code gets its own chunks so that a release of app code does not invalidate the cached
    // framework and UI-kit files. Total download is unchanged; the entry chunk becomes the app itself.
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            {
              name: 'vendor-react',
              test: /node_modules[\\/](react|react-dom|scheduler|react-router|react-router-dom)[\\/]/,
              priority: 30,
            },
            {
              name: 'vendor-ui',
              // Only what the landing page needs. Mantine Charts and Recharts stay in the lazy chunks.
              test: /node_modules[\\/](@mantine[\\/](core|hooks|carousel)|@floating-ui|embla-carousel[^\\/]*|react-remove-scroll[^\\/]*|aria-hidden)[\\/]/,
              priority: 20,
            },
            {
              name: 'vendor-data',
              test: /node_modules[\\/](i18next|react-i18next|@tanstack)[\\/]/,
              priority: 10,
            },
          ],
        },
      },
    },
  },
});
