import { defineConfig, devices } from "@playwright/test";

// Needs the API and the web app running with the sample data. See the README.
export default defineConfig({
  testDir: "./e2e",
  // The tests share one database, but each makes its own tickets, so they can run side by side.
  fullyParallel: true,
  workers: 3,
  timeout: 45_000,
  expect: { timeout: 10_000 },
  reporter: "list",
  use: {
    baseURL: process.env.WEB_URL ?? "http://localhost:3000",
    trace: "retain-on-failure",
    // Set this to use a Chromium you already have.
    launchOptions: { executablePath: process.env.CHROMIUM_PATH },
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"], viewport: { width: 1440, height: 1000 } } }],
});
