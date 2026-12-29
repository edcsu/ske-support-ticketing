import { addDays, fromDateKey } from "./format";
import type { TicketQuery } from "./queries";

/** The filters as they sit in the address bar. Lists repeat, like ?status=New&status=Open. */
export type ListFilter = "status" | "priority" | "agent" | "channel" | "category" | "team" | "tag";
export const listFilters: ListFilter[] = ["status", "priority", "agent", "channel", "category", "team", "tag"];

export type TicketView = "list" | "board" | "calendar";
export const tabs = ["Active", "DueSoon", "Overdue", "Resolved", "All"] as const;
export type Tab = (typeof tabs)[number];

const isDay = (value: string | null): value is string => !!value && /^\d{4}-\d{2}-\d{2}$/.test(value);

/** Turns the address into the filters the API knows. */
export function readFilters(params: URLSearchParams): TicketQuery {
  const list = (key: ListFilter) => (params.getAll(key).length ? params.getAll(key) : undefined);
  const from = params.get("from");
  const to = params.get("to");
  return {
    Q: params.get("q") || undefined,
    Status: list("status") as TicketQuery["Status"],
    Priority: list("priority") as TicketQuery["Priority"],
    Channel: list("channel") as TicketQuery["Channel"],
    Agent: list("agent"),
    Category: list("category"),
    Team: list("team"),
    Tag: list("tag"),
    CustomerId: params.get("customer") ?? undefined,
    CreatedFrom: isDay(from) ? fromDateKey(from).toISOString() : undefined,
    // The last day counts in full.
    CreatedTo: isDay(to) ? addDays(fromDateKey(to), 1).toISOString() : undefined,
  };
}

export function readTab(params: URLSearchParams): Tab {
  const tab = params.get("tab") as Tab;
  return tabs.includes(tab) ? tab : "Active";
}

export function hasFilters(params: URLSearchParams) {
  return ["q", "from", "to", "customer", ...listFilters].some((key) => params.has(key));
}

/** The same filters as a query string, for download links. */
export function toQueryString(query: TicketQuery) {
  const out = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (Array.isArray(value)) value.forEach((v) => out.append(key, String(v)));
    else if (value !== undefined && value !== null) out.set(key, String(value));
  }
  return out;
}
