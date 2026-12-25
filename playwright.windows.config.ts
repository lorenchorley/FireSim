/**
 * The browser tests on a Windows computer: the installed Chrome, headless, with the real graphics card (the container has none and draws WebGL in software).
 * Playwright gives it a temporary profile: the user's own Chrome windows and profile are not touched. One worker, on a port of its own.
 *   npm run build, then: npm run e2e:windows -- e2e/tomah.spec.ts
 * The card is driven through Vulkan: Direct3D (FIRESIM_GL=d3d11) makes the shader compiler print warnings, which the console guard of e2e/fixtures.ts refuses,
 * and OpenGL (gl) loses the page's context. FIRESIM_GL=software draws in software as the container does, to compare.
 */
import { defineConfig, devices } from '@playwright/test';

const port = Number(process.env.FIRESIM_E2E_PORT ?? 4395);
const gl = process.env.FIRESIM_GL ?? 'vulkan';
const args = gl === 'software' ? ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] : [`--use-angle=${gl}`, '--ignore-gpu-blocklist', ...(gl === 'vulkan' ? ['--enable-features=Vulkan'] : [])];

export default defineConfig({
  testDir: 'e2e',
  timeout: 120_000,
  workers: 1,
  projects: [{ name: 'mobile', use: { ...devices['Pixel 7'], baseURL: `http://localhost:${port}`, channel: 'chrome', launchOptions: { args } } }],
  webServer: { command: `npx vite preview --port ${port} --strictPort`, port, reuseExistingServer: false, timeout: 60_000 },
});
