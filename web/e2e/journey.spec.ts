import { readFile } from "node:fs/promises";
import { choose, expect, test, unique, watchErrors } from "./help";

test("a ticket's whole life, from staff and customer side", async ({ as }) => {
  test.setTimeout(90_000);
  const staff = await as("maya");
  const errors = watchErrors(staff);
  const subject = unique("Card was charged twice");

  // Create it, with a file.
  await staff.goto("/tickets/new");
  await staff.getByLabel("Subject").fill(subject);
  await staff.getByLabel("Customer", { exact: false }).first().click();
  await staff.getByPlaceholder("Name, email or company").fill("Hannah");
  await staff.getByRole("option", { name: /Hannah Weiss/ }).click();
  await staff.getByLabel("What's going on?").fill("Two payments left my account.");
  await staff.locator("input[type=file]").setInputFiles({ name: "receipt.txt", mimeType: "text/plain", buffer: Buffer.from("Paid twice: £20, £20") });
  await staff.getByLabel("Category").click();
  await staff.getByRole("option", { name: "Billing" }).click();
  await staff.getByRole("button", { name: "Create ticket" }).click();
  await expect(staff).toHaveURL(/\/tickets\/[0-9a-f-]{36}$/);
  const id = staff.url().split("/").pop()!;
  await expect(staff.getByRole("heading", { name: subject })).toBeVisible();

  // The file comes back exactly as it went in.
  const [file] = await Promise.all([staff.waitForEvent("download"), staff.getByRole("button", { name: /download/i }).first().click()]);
  expect(await readFile(await file.path(), "utf8")).toBe("Paid twice: £20, £20");

  // Drag it from New to Open on the board.
  await staff.goto(`/tickets?view=board&q=${encodeURIComponent(subject)}`);
  const board = staff.getByLabel("Tickets by status");
  const card = board.getByRole("button", { name: new RegExp(subject) });
  await expect(card).toBeVisible();
  const from = (await card.boundingBox())!;
  const to = (await board.getByRole("group", { name: "Open" }).boundingBox())!;
  await staff.mouse.move(from.x + from.width / 2, from.y + from.height / 2);
  await staff.mouse.down();
  await staff.mouse.move(to.x + to.width / 2, to.y + 90, { steps: 12 });
  const saved = staff.waitForResponse((r) => r.request().method() === "PATCH" && r.url().endsWith("/api/v1/tickets"));
  await staff.mouse.up();
  expect((await saved).ok()).toBeTruthy();
  await expect(board.getByRole("group", { name: "Open" }).getByText(subject)).toBeVisible();

  // Both sides have the ticket open, and see each other's messages without a reload.
  await staff.goto(`/tickets/${id}`);
  await expect(staff.getByLabel("Status", { exact: true })).toContainText("Open");
  const customer = await as("hannah.weiss");
  const customerErrors = watchErrors(customer);
  await customer.goto(`/portal/tickets/${id}`);
  await expect(customer.getByRole("heading", { name: subject })).toBeVisible();

  await staff.getByRole("textbox", { name: "Reply" }).fill("Sorry about that. I'm checking now.");
  await staff.getByRole("button", { name: "Send reply" }).click();
  await expect(customer.getByText("Sorry about that. I'm checking now.")).toBeVisible();

  await staff.getByRole("tab", { name: "Internal note" }).or(staff.getByRole("radio", { name: "Internal note" })).or(staff.getByRole("button", { name: "Internal note" })).first().click();
  await staff.getByRole("textbox", { name: "Internal note" }).fill("Second charge is ours. Refund it.");
  await staff.getByRole("button", { name: "Add note" }).click();
  await expect(staff.getByText("Second charge is ours. Refund it.")).toBeVisible();

  await choose(staff, "Status", "Pending");
  await expect(customer.getByText("Pending").first()).toBeVisible();
  await customer.getByLabel("Your reply").fill("Thank you, waiting for it.");
  await customer.getByRole("button", { name: "Send reply" }).click();
  await expect(staff.getByText("Thank you, waiting for it.")).toBeVisible();
  // A reply starts the clock again.
  await expect(staff.getByLabel("Status", { exact: true })).toContainText("Open");
  // The note must never reach the customer.
  await customer.reload();
  await expect(customer.getByText("Thank you, waiting for it.")).toBeVisible();
  await expect(customer.getByText("Refund it.")).toHaveCount(0);

  // Resolve, rate, and see the rating.
  await choose(staff, "Status", "Resolved");
  await expect(customer.getByText("How did we do?")).toBeVisible();
  await customer.getByRole("slider", { name: "Your rating" }).press("End");
  await customer.getByLabel("Anything to add?").fill("Quick and kind.");
  await customer.getByRole("button", { name: "Send rating" }).click();
  await expect(customer.getByText("Thanks for your rating")).toBeVisible();
  await staff.reload();
  await expect(staff.getByText("Quick and kind.")).toBeVisible();

  // Delete the file.
  await staff.getByRole("button", { name: /delete/i }).first().click();
  await staff.getByRole("dialog").getByRole("button", { name: "Delete" }).click();
  await expect(staff.getByText("No files yet.")).toBeVisible();

  expect(errors).toEqual([]);
  expect(customerErrors).toEqual([]);
});

test("each export downloads", async ({ as }) => {
  const page = await as("sofia");
  await page.goto("/tickets");
  for (const [name, ending, start] of [["PDF", "pdf", "%PDF"], ["Excel", "xlsx", "PK"], ["CSV", "csv", ""]]) {
    await page.getByRole("button", { name: "Export" }).click();
    const [file] = await Promise.all([page.waitForEvent("download"), page.getByRole("menuitem", { name: new RegExp(name) }).click()]);
    expect(file.suggestedFilename()).toMatch(new RegExp(`\\.${ending}$`));
    const bytes = await readFile(await file.path());
    expect(bytes.length).toBeGreaterThan(500);
    expect(bytes.subarray(0, start.length).toString("latin1")).toBe(start);
  }
});
