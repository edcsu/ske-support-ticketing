"use client";

import type { ReactNode } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { ExportMenu } from "@/components/app/export-menu";
import { LoadError, Loading, Page, Panel } from "@/components/app/bits";
import { StatCard } from "@/components/charts/stat";
import { Table, type TableColumn } from "@/components/glint/table";
import { DateRangePicker } from "@/components/overtrue/date-range-picker";
import { PageHeader } from "@/components/overtrue/page-header";
import { PairedBarChart } from "@/components/overtrue/paired-bar-chart";
import { Person, PriorityLabel } from "@/components/tickets/badges";
import { api, get } from "@/lib/api";
import { addDays, formatDay, formatDuration, formatPercent, fromDateKey, toDateKey } from "@/lib/format";
import { keys } from "@/lib/queries";
import type { Report } from "@/lib/types";

const time = (minutes: number | null) => (minutes === null ? "–" : formatDuration(minutes));

/** Adds the missing days, then groups long stretches by week so the bars stay readable. */
function volume(days: Report["days"], from: Date, to: Date) {
  const known = new Map(days.map((d) => [d.date, d]));
  const all: { date: Date; created: number; resolved: number }[] = [];
  for (let day = from; day <= to; day = addDays(day, 1)) {
    const found = known.get(toDateKey(day));
    all.push({ date: day, created: found?.created ?? 0, resolved: found?.resolved ?? 0 });
  }
  const step = all.length <= 45 ? 1 : all.length <= 200 ? 7 : 30;
  const groups = [];
  for (let i = 0; i < all.length; i += step) {
    const part = all.slice(i, i + step);
    groups.push({
      label: formatDay(part[0].date),
      values: { created: part.reduce((n, d) => n + d.created, 0), resolved: part.reduce((n, d) => n + d.resolved, 0) },
    });
  }
  return { groups, per: step === 1 ? "each day" : step === 7 ? "each week" : "every 30 days" };
}

type WithId<T> = T & { id: string };

const agentColumns: TableColumn<WithId<Report["agents"][number]>>[] = [
  { key: "name", header: "Agent", cell: (a) => <Person name={a.name} /> },
  { key: "active", header: "Active now", align: "right" },
  { key: "overdue", header: "Overdue now", align: "right", cell: (a) => <span className={a.overdue ? "font-medium text-destructive" : undefined}>{a.overdue}</span> },
  { key: "resolved", header: "Resolved", align: "right" },
  { key: "sla", header: "In time", align: "right", cell: (a) => formatPercent(a.slaMet, a.resolved) },
  { key: "reply", header: "First reply", align: "right", cell: (a) => time(a.averageFirstReplyMinutes) },
  { key: "time", header: "Time to resolve", align: "right", cell: (a) => time(a.averageResolveMinutes) },
  { key: "rating", header: "Rating", align: "right", cell: (a) => (a.rating === null ? "–" : `${a.rating.toFixed(1)} (${a.ratings})`) },
];
const categoryColumns: TableColumn<WithId<Report["categories"][number]>>[] = [
  { key: "name", header: "Category" },
  { key: "created", header: "New", align: "right" },
  { key: "resolved", header: "Resolved", align: "right" },
  { key: "sla", header: "In time", align: "right", cell: (c) => formatPercent(c.slaMet, c.resolved) },
  { key: "time", header: "Time to resolve", align: "right", cell: (c) => time(c.averageResolveMinutes) },
];
const slaColumns: TableColumn<WithId<Report["priorities"][number]>>[] = [
  { key: "priority", header: "Priority", cell: (p) => <PriorityLabel priority={p.priority} /> },
  { key: "target", header: "Target", align: "right", cell: (p) => formatDuration(p.targetMinutes) },
  { key: "resolved", header: "Resolved", align: "right" },
  { key: "sla", header: "In time", align: "right", cell: (p) => formatPercent(p.slaMet, p.resolved) },
  { key: "time", header: "Time to resolve", align: "right", cell: (p) => time(p.averageResolveMinutes) },
];

const Numbers = ({ children }: { children: ReactNode }) => <div className="-mx-2 [&_td]:tabular-nums">{children}</div>;

export function ReportsScreen() {
  const router = useRouter();
  const params = useSearchParams();
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  const day = (key: string, fallback: Date) => {
    const value = params.get(key);
    return value && /^\d{4}-\d{2}-\d{2}$/.test(value) ? fromDateKey(value) : fallback;
  };
  const from = day("from", addDays(today, -29));
  const to = day("to", today);
  // The API leaves out the end moment, so ask up to the start of the next day.
  const query = { from: from.toISOString(), to: addDays(to, 1).toISOString() };

  const report = useQuery({
    queryKey: [...keys.reports, query],
    queryFn: () => get(api.GET("/api/v1/reports", { params: { query } })),
    placeholderData: keepPreviousData,
  });
  const exportUrl = (name: string) => (format: string) => `/api/v1/reports/${name}/export?${new URLSearchParams({ ...query, format })}`;
  const data = report.data;
  const days = data && volume(data.days, from, to);

  return (
    <Page className="gap-4">
      <PageHeader
        title="Reports"
        description="How the team is doing."
        actions={
          <DateRangePicker value={{ from, to }} locale="en-GB" align="end" maxDate={today} maxDays={730}
            onChange={(r) => router.push(`/reports?from=${toDateKey(r.from)}&to=${toDateKey(r.to)}`, { scroll: false })}
            triggerClassName="h-9 rounded-full px-3.5 text-[13px]" />
        }
      />
      {report.isError && <LoadError error={report.error} retry={() => report.refetch()} />}
      {report.isPending && <Loading rows={10} />}
      {data && days && (
        <div className="grid grid-cols-[minmax(0,1fr)] gap-4 transition-opacity aria-busy:opacity-60" aria-busy={report.isPlaceholderData}>
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
            <StatCard title="New tickets" value={data.created} now={data.created} before={data.createdBefore} note="Against the stretch before" />
            <StatCard title="Resolved" value={data.resolved} now={data.resolved} before={data.resolvedBefore} goodWhen="up" note="Against the stretch before" />
            <StatCard title="Resolved in time" value={formatPercent(data.slaMet, data.resolved)} note={`${data.slaMet} of ${data.resolved}`} />
            <StatCard title="Time to resolve" value={time(data.averageResolveMinutes)} note="Average, without paused time" />
            <StatCard title="Customer rating" value={data.rating === null ? "–" : data.rating.toFixed(1)}
              note={data.ratings ? `From ${data.ratings} ${data.ratings === 1 ? "rating" : "ratings"}` : "No ratings yet"} />
          </div>

          <PairedBarChart
            title="Ticket volume"
            description={`New and resolved, ${days.per}`}
            actions={<ExportMenu name="volume" url={exportUrl("volume")} />}
            data={days.groups}
            series={[
              { key: "created", label: "Created", color: "var(--chart-1)" },
              { key: "resolved", label: "Resolved", color: "var(--chart-2)" },
            ]}
            height={230}
          />

          <Panel title="Agents" actions={<ExportMenu name="agents" url={exportUrl("agents")} />}>
            <Numbers><Table columns={agentColumns} rows={data.agents.map((a) => ({ ...a, id: a.agentId ?? "none" }))} selectable={false} stickyHeader={false} /></Numbers>
          </Panel>

          <div className="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-2">
            <Panel title="Deadlines by priority" actions={<ExportMenu name="sla" url={exportUrl("sla")} />}>
              <Numbers><Table columns={slaColumns} rows={data.priorities.map((p) => ({ ...p, id: p.priority }))} selectable={false} stickyHeader={false} /></Numbers>
            </Panel>
            <Panel title="Categories" actions={<ExportMenu name="categories" url={exportUrl("categories")} />}>
              <Numbers><Table columns={categoryColumns} rows={data.categories.map((c) => ({ ...c, id: c.name }))} selectable={false} stickyHeader={false} empty="Nothing in this stretch." /></Numbers>
            </Panel>
          </div>

          <Panel title="New tickets by channel">
            {data.channels.length ? (
              <ul className="grid gap-3">
                {data.channels.map((c) => (
                  <li key={c.name} className="grid grid-cols-[4rem_minmax(0,1fr)_3rem] items-center gap-3 text-[13px]">
                    <span>{c.name}</span>
                    <span aria-hidden className="h-3 rounded-full bg-muted">
                      <span className="block h-full rounded-full bg-chart-1" style={{ width: `${(c.count / Math.max(...data.channels.map((x) => x.count))) * 100}%` }} />
                    </span>
                    <span className="text-right font-medium tabular-nums">{c.count}</span>
                  </li>
                ))}
              </ul>
            ) : <p className="text-muted-foreground">Nothing in this stretch.</p>}
          </Panel>
        </div>
      )}
    </Page>
  );
}
