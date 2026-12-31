"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { IconTicket } from "@tabler/icons-react";
import { ExportMenu } from "@/components/app/export-menu";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { buttonVariants } from "@/components/glint/button";
import { Pagination } from "@/components/glint/pagination";
import { StretchTabs } from "@/components/glint/stretch-tabs";
import type { SortState } from "@/components/glint/table";
import { EmptyState } from "@/components/overtrue/empty-state";
import { PageHeader } from "@/components/overtrue/page-header";
import { BulkBar } from "@/components/tickets/bulk-bar";
import { FilterBar } from "@/components/tickets/filter-bar";
import { SavedViews } from "@/components/tickets/saved-views";
import { TicketBoard } from "@/components/tickets/ticket-board";
import { TicketCalendar } from "@/components/tickets/ticket-calendar";
import { TicketTable } from "@/components/tickets/ticket-table";
import { useFeature, useTickets } from "@/lib/queries";
import { hasFilters, readFilters, readTab, tabs, toQueryString, type Tab, type TicketView } from "@/lib/ticket-filters";
import { cn } from "@/lib/utils";

const pageSize = 10;
const tabLabels: Record<Tab, string> = { Active: "Active", DueSoon: "Due soon", Overdue: "Overdue", Resolved: "Resolved", All: "All" };
const viewLabels: Record<TicketView, string> = { list: "List", board: "Board", calendar: "Calendar" };

const toSort = (value: string | null): SortState =>
  value ? { key: value.replace(/^-/, ""), direction: value.startsWith("-") ? "desc" : "asc" } : { key: "number", direction: "desc" };
const fromSort = (sort: SortState) => sort && `${sort.direction === "desc" ? "-" : ""}${sort.key}`;

export function TicketsScreen() {
  const router = useRouter();
  const params = new URLSearchParams(useSearchParams());
  const hasCalendar = useFeature("calendar-view");
  const [selected, setSelected] = useState<string[]>([]);

  const views = (Object.keys(viewLabels) as TicketView[]).filter((v) => v !== "calendar" || hasCalendar);
  const view = views.find((v) => v === params.get("view")) ?? "list";
  const tab = readTab(params);
  const page = Math.max(1, Number(params.get("page")) || 1);
  const filters = readFilters(params);
  const listQuery = { ...filters, Tab: tab, Sort: params.get("sort") ?? undefined };
  // The board and calendar only need the counts for the header.
  const tickets = useTickets({ ...listQuery, page, pageSize: view === "list" ? pageSize : 1 });
  const counts = tickets.data?.counts;

  /** Everything you pick goes in the address, so it can be shared and the back button works. */
  const change = (edit: (p: URLSearchParams) => void) => {
    const next = new URLSearchParams(params);
    next.delete("page");
    edit(next);
    setSelected([]);
    router.push(`/tickets?${next}`, { scroll: false });
  };

  const total = tickets.data?.total ?? 0;
  const first = total ? (page - 1) * pageSize + 1 : 0;

  return (
    <Page>
      <PageHeader
        title="Tickets"
        description={counts ? `${counts.active} active, ${counts.overdue} overdue` : "Loading"}
        actions={
          <>
            <StretchTabs
              label="How to show tickets"
              options={views.map((v) => viewLabels[v])}
              value={viewLabels[view]}
              onChange={(label) => change((p) => {
                const next = views.find((v) => viewLabels[v] === label)!;
                if (next === "list") p.delete("view");
                else p.set("view", next);
              })}
              className="[&_button]:h-7 [&_button]:px-3.5 [&_button]:text-[13px]"
            />
            <SavedViews query={params.toString()} open={(q) => { setSelected([]); router.push(`/tickets?${q}`); }} />
            <ExportMenu name="tickets" url={(format) => {
              const q = toQueryString(view === "list" ? listQuery : filters);
              q.set("format", format);
              return `/api/v1/tickets/export?${q}`;
            }} />
          </>
        }
      />
      <section className="grid min-w-0 grid-cols-[minmax(0,1fr)] gap-3 rounded-3xl border border-border bg-card p-3 shadow-[0_1px_2px_rgb(0_0_0/0.03)]">
        <FilterBar params={params} change={change} start={view === "list" && (
<div role="group" aria-label="Quick filters" className="flex max-w-full overflow-x-auto rounded-full bg-muted p-1">
              {tabs.map((t) => (
                <button
                  key={t}
                  type="button"
                  aria-pressed={t === tab}
                  onClick={() => change((p) => (t === "Active" ? p.delete("tab") : p.set("tab", t)))}
                  className={cn(
                    "inline-flex h-7 shrink-0 items-center gap-1.5 rounded-full px-3 text-[13px] text-muted-foreground outline-none transition-colors hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring",
                    t === tab && "bg-card font-medium text-foreground shadow-sm ring-1 ring-border/60",
                  )}
                >
                  {tabLabels[t]}
                  {counts && (
                    <span className={cn("tabular-nums", t === "Active" && "text-primary", t === "DueSoon" && "text-amber-800 dark:text-amber-300", t === "Overdue" && "text-red-700 dark:text-red-400")}>
                      {{ Active: counts.active, DueSoon: counts.dueSoon, Overdue: counts.overdue, Resolved: counts.resolved, All: counts.all }[t]}
                    </span>
                  )}
                </button>
              ))}
            </div>
        )} />

        {view === "board" && <TicketBoard filters={filters} />}
        {view === "calendar" && <TicketCalendar filters={filters} />}
        {view === "list" && (
          <>
            {selected.length > 0 && <BulkBar ids={selected} clear={() => setSelected([])} />}
            {tickets.isError ? (
              <LoadError error={tickets.error} retry={() => tickets.refetch()} />
            ) : tickets.isPending ? (
              <Loading rows={10} />
            ) : (
              <div className={cn("min-w-0 transition-opacity", tickets.isPlaceholderData && "opacity-60")} aria-busy={tickets.isPlaceholderData}>
                <TicketTable
                  rows={tickets.data.items}
                  sort={toSort(params.get("sort"))}
                  onSortChange={(sort) => change((p) => { const s = fromSort(sort); if (s) p.set("sort", s); else p.delete("sort"); })}
                  selected={selected}
                  onSelectionChange={setSelected}
                  empty={
                    <EmptyState
                      icon={<IconTicket />}
                      title={hasFilters(params) ? "No tickets match" : "Nothing here"}
                      description={hasFilters(params) ? "Try fewer filters, or a different word." : "When a ticket fits this tab, you'll see it here."}
                      action={<Link href="/tickets/new" className={buttonVariants({ variant: "outline" })}>New ticket</Link>}
                    />
                  }
                />
              </div>
            )}
            {total > 0 && (
              <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border px-2 pt-3">
                <p className="text-[13px] text-muted-foreground tabular-nums" role="status">
                  {first} to {Math.min(page * pageSize, total)} of {total} tickets
                </p>
                {total > pageSize && (
                  <Pagination total={Math.ceil(total / pageSize)} page={page} onPageChange={(next) => change((p) => p.set("page", String(next)))} className="[&_button]:h-8 [&_button]:min-w-8 [&_button]:text-[13px]" />
                )}
              </div>
            )}
          </>
        )}
      </section>
    </Page>
  );
}
