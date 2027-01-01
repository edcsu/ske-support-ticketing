import { choose, expect, makeTicket, test, unique, watchErrors } from "./help";

test("filters, bulk changes, merging and search", async ({ as }) => {
  const page = await as("noah");
  const errors = watchErrors(page);
  const group = unique("Bulk");
  const first = await makeTicket(page, `${group} one`, "Hannah");
  const second = await makeTicket(page, `${group} two`, "Hannah");

  await page.goto("/tickets");
  await page.getByRole("searchbox", { name: "Search tickets" }).fill(group);
  await expect(page).toHaveURL(/q=Bulk/);
  await expect(page.getByRole("row")).toHaveCount(3);
  await page.getByRole("checkbox").first().check();
  await page.getByRole("button", { name: /^Assign/ }).click();
  await page.getByRole("menuitem", { name: "Noah Brooks" }).click();
  await expect(page.getByRole("row").filter({ hasText: "Noah B." })).toHaveCount(2);

  await page.goto(`/tickets/${second.id}`);
  await page.getByRole("button", { name: "Merge" }).click();
  await page.getByRole("dialog").getByLabel("Ticket number").fill(String(first.number));
  await page.getByRole("dialog").getByRole("button", { name: "Merge" }).click();
  await expect(page.getByText("This ticket was merged into")).toBeVisible();

  await page.keyboard.press("Control+k");
  await page.keyboard.type(`${group} one`);
  await page.getByRole("option", { name: new RegExp(`${group} one`) }).click();
  await expect(page).toHaveURL(new RegExp(first.id));
  expect(errors).toEqual([]);
});

test("two people editing the same ticket don't overwrite each other", async ({ as }) => {
  const page = await as("amara");
  const { id } = await makeTicket(page, unique("Edit clash"), "Hannah");
  const other = await page.context().newPage();
  await page.goto(`/tickets/${id}/edit`);
  await other.goto(`/tickets/${id}/edit`);
  await page.getByLabel("Subject").fill(unique("First save"));
  await other.getByLabel("Subject").fill(unique("Second save"));
  await page.getByRole("button", { name: "Save changes" }).click();
  await expect(page.getByRole("heading", { name: /First save/ })).toBeVisible();
  await other.getByRole("button", { name: "Save changes" }).click();
  await expect(other.getByRole("alert").first()).toBeVisible();
  await expect(other).toHaveURL(/edit$/);
});

test("a manager writes an article and invites a customer", async ({ as, browser }) => {
  const page = await as("sofia");
  const errors = watchErrors(page);
  const title = unique("Change your plan");
  await page.goto("/knowledge-base/new");
  await page.getByLabel("Title").fill(title);
  await page.getByLabel("Topic").fill("Billing");
  await page.getByLabel("Article text").fill("## Steps\n\n- Open **Billing**\n\n<script>alert(1)</script>");
  await page.getByRole("tab", { name: "Preview" }).click();
  await expect(page.getByRole("heading", { name: "Steps" })).toBeVisible();
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page).toHaveURL(/knowledge-base\/[0-9a-f-]{36}$/);
  await page.getByRole("button", { name: "Delete" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Delete" }).click();
  await expect(page).toHaveURL(/knowledge-base$/);

  const name = unique("Zed Test");
  const email = `${name.replaceAll(" ", ".").toLowerCase()}@example.com`;
  await page.goto("/customers");
  await page.getByRole("button", { name: "Add customer" }).click();
  const sheet = page.getByRole("dialog");
  await sheet.getByLabel("Name").fill(name);
  await sheet.getByLabel("Email").fill(email);
  await sheet.getByRole("button", { name: "Save" }).click();
  await page.getByRole("searchbox", { name: "Search customers" }).fill(name);
  await page.getByRole("button", { name: `Actions for ${name}` }).click();
  await page.getByRole("menuitem", { name: "Give portal access" }).click();
  const box = page.getByLabel("Set-up link", { exact: true });
  await expect(box).toHaveValue(/^http/);
  const link = await box.inputValue();

  // The new customer picks a password with that link and gets in.
  const guest = await (await browser.newContext()).newPage();
  await guest.goto(new URL(link).pathname + new URL(link).search);
  for (const field of await guest.locator("input[type=password]").all()) await field.fill("Blue-Lamp-Forty-2");
  await guest.locator("button[type=submit]").click();
  await guest.getByRole("link", { name: "Sign in" }).click();
  await guest.getByLabel("Email").fill(email);
  await guest.getByLabel("Password", { exact: true }).fill("Blue-Lamp-Forty-2");
  await guest.getByRole("button", { name: "Sign in" }).click();
  await expect(guest.getByText("No tickets yet")).toBeVisible();
  await guest.context().close();
  expect(errors).toEqual([]);
});

test("an admin switches on automation and a rule does its job", async ({ as }) => {
  const page = await as("admin");
  const word = unique("zebra").replace(" ", "");
  await page.goto("/admin?section=flags");
  const flag = page.getByRole("switch", { name: "Automation is on" });
  await expect(flag).toBeVisible();
  if (!(await flag.isChecked())) await flag.click();
  await expect(flag).toBeChecked();
  await expect(flag).toBeEnabled();
  try {
    await page.goto("/automation");
    await page.getByRole("button", { name: "New rule" }).first().click();
    await page.getByLabel("Name").fill(`Rule ${word}`);
    await page.getByRole("button", { name: "Add a condition" }).click();
    await choose(page, "What to check", "Subject has the words");
    const words = page.getByRole("combobox", { name: "Subject has the words" });
    await words.fill(word);
    await words.press("Enter");
    await page.keyboard.press("Escape");
    await choose(page, "Set priority", "Urgent");
    await page.getByRole("button", { name: "Save rule" }).click();
    await expect(page.getByRole("heading", { name: `Rule ${word}` })).toBeVisible();

    const { id } = await makeTicket(page, `About a ${word}`, "Hannah");
    await page.goto(`/tickets/${id}`);
    await expect(page.getByLabel("Priority", { exact: true })).toContainText("Urgent", { timeout: 15_000 });

    await page.goto("/automation");
    await page.getByRole("button", { name: `Actions for Rule ${word}` }).click();
    await page.getByRole("menuitem", { name: "Delete" }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Delete" }).click();
    await expect(page.getByRole("heading", { name: `Rule ${word}` })).toHaveCount(0);
  } finally {
    await page.goto("/admin?section=flags");
    await flag.click();
    await expect(flag).not.toBeChecked();
    await expect(flag).toBeEnabled();
  }
});
