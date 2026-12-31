import { expect, test as base, type Browser, type Page } from "@playwright/test";

const password = process.env.E2E_PASSWORD ?? "support-desk-dev";

/** Fails a test when the page logs an error, like something blocked by the content policy. */
export function watchErrors(page: Page) {
  const errors: string[] = [];
  page.on("pageerror", (e) => errors.push(e.message));
  page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
  return errors;
}

/** Opens a fresh browser window signed in as this person. */
async function signIn(browser: Browser, email: string) {
  const page = await (await browser.newContext({ viewport: { width: 1440, height: 1000 } })).newPage();
  await page.goto("/login");
  await page.getByLabel("Email").fill(`${email}@example.com`);
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Sign in" }).click();
  await page.waitForURL(/\/(dashboard|portal)/);
  // Make sure we really are who we said we are.
  expect((await (await page.request.get("/api/v1/auth/me")).json()).email).toBe(`${email}@example.com`);
  return page;
}

/** Picks from one of our select boxes. */
export async function choose(page: Page, label: string, option: string) {
  await page.getByLabel(label, { exact: true }).click();
  await page.getByRole("option", { name: option, exact: true }).click();
}

/** Makes a ticket the quick way and gives back its ID. */
export async function makeTicket(page: Page, subject: string, customer: string) {
  const headers = { "X-Requested-By": "web" };
  const people = await (await page.request.get(`/api/v1/customers?Q=${encodeURIComponent(customer)}`)).json();
  const lookups = await (await page.request.get("/api/v1/tickets/lookups")).json();
  const made = await page.request.post("/api/v1/tickets", {
    headers,
    data: {
      subject, description: "Made by a browser test.", customerId: people.items[0].id, categoryId: lookups.categories[0].id,
      priority: "Medium", channel: "Phone", assigneeId: null, teamId: null, tags: [],
    },
  });
  expect(made.ok()).toBeTruthy();
  return (await made.json()) as { id: string; number: number };
}

export const unique = (text: string) => `${text} ${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}`;
type People = { as: (email: string) => Promise<Page> };

/** `as("maya")` opens a window for Maya. Every window closes when the test ends. */
export const test = base.extend<People>({
  as: async ({ browser }, run) => {
    const pages: Page[] = [];
    await run(async (email) => {
      const page = await signIn(browser, email);
      pages.push(page);
      return page;
    });
    await Promise.all(pages.map((p) => p.context().close()));
  },
});
export { expect };
