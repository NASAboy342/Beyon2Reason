import { defineConfig } from '@playwright/test'

// Servers are owned by the run-test / stop-test skills (no webServer block): start the app first.
export default defineConfig({
  testDir: './e2e',
  timeout: 45_000,
  // One real simulation backend is shared by every test: run them one after another so a "Reset" or a paused sim in one test
  // cannot be seen by another.
  workers: 1,
  use: { baseURL: 'http://localhost:5173' },
  projects: [
    {
      name: 'chromium',
      use: {
        browserName: 'chromium',
        // Headless Chromium has no GPU: software WebGL (SwiftShader) so the WebGL2 renderer can run.
        launchOptions: { args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] },
      },
      testIgnore: /native-fidelity\.spec\.ts/,
    },
    { name: 'webkit', use: { browserName: 'webkit' }, testMatch: /native-fidelity\.spec\.ts/ },
  ],
})
