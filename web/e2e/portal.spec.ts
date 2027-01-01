import { expect, makeTicket, test, unique, watchErrors } from "./help";

test("a customer finds help and sends a ticket", async ({ as }) => {
  const page = await as("hannah.weiss");
  const errors = watchErrors(page);
  const subject = unique("Refund has not arrived");
  await page.getByRole("link", { name: "New ticket" }).click();
  await page.getByLabel("Subject").fill(subject);
  await expect(page.getByRole("link", { name: /How refunds work/ })).toBeVisible();
  await page.getByLabel("Category").click();
  await page.getByRole("option", { name: "Billing" }).click();
  await page.getByLabel("What's going on?").fill("It's been two weeks.");
  await page.getByRole("button", { name: "Send", exact: true }).click();
  await expect(page.getByRole("heading", { name: subject })).toBeVisible();

  await page.getByRole("link", { name: "Help", exact: true }).click();
  await page.getByRole("link", { name: /Reset your password/ }).click();
  await expect(page.getByRole("heading", { name: "Reset your password" })).toBeVisible();
  expect(errors).toEqual([]);
});

test("customers only see what's theirs", async ({ as }) => {
  const staff = await as("maya");
  const subject = unique("Hannah's own ticket");
  const { id } = await makeTicket(staff, subject, "Hannah");

  // Priya leads the same company, so Priya sees it. Daniel leads another one.
  const lead = await as("priya.nair");
  await lead.goto(`/portal?view=company&q=${encodeURIComponent(subject)}`);
  await expect(lead.getByText(subject)).toBeVisible();
  const stranger = await as("daniel.osei");
  await stranger.goto(`/portal/tickets/${id}`);
  await expect(stranger.getByRole("alert").first()).toBeVisible();
  await expect(stranger.getByText(subject)).toHaveCount(0);

  // Hannah isn't a lead, and staff pages send customers home.
  const hannah = await as("hannah.weiss");
  await expect(hannah.getByText("Whole company")).toHaveCount(0);
  await hannah.goto("/tickets");
  await expect(hannah).toHaveURL(/\/portal/);
});

test("a wrong address shows the not found page", async ({ as }) => {
  const page = await as("hannah.weiss");
  const answer = await page.goto("/portal/no-such-page");
  expect(answer?.status()).toBe(404);
  await expect(page.getByRole("heading", { name: "This page doesn't exist" })).toBeVisible();
});
