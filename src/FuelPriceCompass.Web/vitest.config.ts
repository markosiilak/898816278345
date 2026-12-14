import { defineConfig, mergeConfig } from 'vitest/config';
import viteConfig from './vite.config';

// Tests run in jsdom with the same aliases as the app. Setup adds jest-dom matchers and i18n.
export default mergeConfig(
  viteConfig,
  defineConfig({
    test: {
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
      include: ['src/**/*.test.{ts,tsx}'],
      css: false,
    },
  }),
);
