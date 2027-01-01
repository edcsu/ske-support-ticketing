"use client";

import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { IconAlertTriangle, IconClockExclamation, IconHourglassHigh, IconInbox, IconTicket, IconUserQuestion, type Icon } from "@tabler/icons-react";
import { LoadError, Loading, Page, Panel } from "@/components/app/bits";
import { Ring, type Slice } from "@/components/charts/ring";
import { StatCard } from "@/components/charts/stat";
import { buttonVariants } from "@/components/glint/button";
import { PairedBarChart } from "@/components/overtrue/paired-bar-chart";
import { PriorityLabel, SlaBadge } from "@/components/tickets/badges";
import { api, get } from "@/lib/api";
import { formatDuration, formatPercent } from "@/lib/format";
import { keys, useMe, useTickets } from "@/lib/queries";
import type { Dashboard } from "@/lib/types";
import { useNow } from "@/hooks/use-now";

const colors = ["var(--chart-1)", "var(--chart-2)", "var(--chart-3)", "var(--chart-4)", "var(--chart-5)"];
const grey = "color-mix(in oklab, var(--muted-foreground) 45%, var(--card))";

/** Five colours at most. Anyone past that goes into one grey "Everyone else". */
function agentSlices(agents: Dashboard["last30Days"]["agents"]): Slice[] {
  const busy = agents.filter((a) => a.agentId && a.active > 0).sort((a, b) => b.active - a.active);
  const named = busy.slice(0, colors.length).sort((a, b) => a.name.localeCompare(b.name));
  const rest = busy.slice(colors.length).reduce((sum, a) => sum + a.active, 0);
  const nobody = agents.find((a) => !a.agentId)?.active ?? 0;
  return [
    ...named.map((a, i) => ({ name: a.name, value: a.active, color: colors[i], href: `/tickets?agent=${a.agentId}` })),
    ...(rest ? [{ name: "Everyone else", value: rest, color: grey }] : []),
    ...(nobody ? [{ name: "Unassigned", value: nobody, color: grey, href: "/tickets?agent=none" }] : []),
  ];
}

function categorySlices(categories: Dashboard["last30Days"]["categories"]): Slice[] {
  const used = categories.filter((c) => c.created > 0).sort((a, b) => b.created - a.created);
  const named = used.slice(0, colors.length).sort((a, b) => a.name.localeCompare(b.name));
  const rest = used.slice(colors.length).reduce((sum, c) => sum + c.created, 0);
  return [
    ...named.map((c, i) => ({ name: c.name, value: c.created, color: colors[i] })),
    ...(rest ? [{ name: "All the others", value: rest, color: grey }] : []),
  ];
}

function greeting(now: number) {
  const hour = new Date(now).getHours();
  return hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";
}

function OverviewTile({ href, icon: Icon, value, label, extra }: { href: string; icon: Icon; value: number; label: string; extra?: string }) {
  return (
    <Link
      href={href}
      className="group rounded-2xl border border-white/70 bg-white/55 p-4 shadow-[0_1px_2px_rgb(30_64_175/0.06)] backdrop-blur-md transition-colors outline-none hover:bg-white/80 focus-visible:ring-[3px] focus-visible:ring-ring/50 dark:border-white/10 dark:bg-white/[0.06] dark:hover:bg-white/[0.1]"
    >
      <span className="flex items-baseline gap-1.5">
        <span className="text-2xl font-semibold tracking-tight">{value}</span>
        {extra && <span className="text-xs text-foreground/65">({extra})</span>}
        <Icon className="ml-auto size-4.5 self-center text-foreground/50" aria-hidden />
      </span>
      <span className="mt-0.5 block text-[13px]">{label}</span>
    </Link>
  );
}

export function DashboardScreen() {
  const now = useNow();
  const { data: me } = useMe();
  const { data, error, isPending, refetch } = useQuery({
    queryKey: keys.dashboard,
    queryFn: () => get(api.GET("/api/v1/dashboard")),
    refetchInterval: 60_000,
  });
  // Paused ones can't run late, so the nearest deadline comes from New and Open only.
  const urgent = useTickets({ Status: ["New", "Open"], Sort: "due", pageSize: 6 });

  if (error && !data) return <Page className="max-w-xl pt-16"><LoadError error={error} retry={() => refetch()} /></Page>;
  if (isPending) return <Page><Loading rows={10} /></Page>;

  const month = data.last30Days;
  const count = (status: string) => data.byStatus.find((s) => s.status === status)?.count ?? 0;
  const months = data.months.map((m) => {
    const [year, number] = m.month.split("-").map(Number);
    return { label: new Date(year, number - 1, 1).toLocaleDateString("en-GB", { month: "short" }), values: { created: m.created, resolved: m.resolved } };
  });
  const yearCreated = data.months.reduce((sum, m) => sum + m.created, 0);
  const yearResolved = data.months.reduce((sum, m) => sum + m.resolved, 0);

  return (
    <Page className="gap-4">
      <div>
        <h1 className="text-2xl leading-8 font-medium tracking-tight" suppressHydrationWarning>{greeting(now)}, {me?.name.split(" ")[0]}</h1>
        <p className="mt-1 text-muted-foreground">
          {data.overdue ? `${data.overdue} ${data.overdue === 1 ? "ticket is" : "tickets are"} running late.` : "Nothing is running late."}
        </p>
      </div>

      <section
        aria-labelledby="overview"
        className="relative overflow-hidden rounded-3xl border border-border bg-[radial-gradient(60%_160%_at_0%_110%,#c7b8ff_0%,transparent_60%),radial-gradient(45%_150%_at_48%_120%,#7eb0ff_0%,transparent_65%),radial-gradient(40%_140%_at_72%_-20%,#9fe6f5_0%,transparent_70%),radial-gradient(35%_120%_at_100%_110%,#ffe2ae_0%,transparent_65%)] bg-[#e8f3ff] p-4 sm:p-5 dark:bg-[radial-gradient(60%_160%_at_0%_110%,#4a3a8f_0%,transparent_60%),radial-gradient(45%_150%_at_48%_120%,#234c94_0%,transparent_65%),radial-gradient(40%_140%_at_72%_-20%,#155e70_0%,transparent_70%),radial-gradient(35%_120%_at_100%_110%,#614a1d_0%,transparent_65%)] dark:bg-[#141a26]"
      >
        <h2 id="overview" className="text-[15px] font-medium">Right now</h2>
        <p className="text-[13px] text-foreground/70">Every ticket that still needs someone</p>
        <div className="mt-4 grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">
          <OverviewTile href="/tickets" icon={IconTicket} value={data.active} label="Active tickets" extra={`${count("Pending")} pending`} />
          <OverviewTile href="/tickets?status=New" icon={IconInbox} value={count("New")} label="Not started" />
          <OverviewTile href="/tickets?agent=none" icon={IconUserQuestion} value={data.unassigned} label="Unassigned" />
          <OverviewTile href="/tickets?tab=DueSoon" icon={IconHourglassHigh} value={data.dueSoon} label="Due soon" />
          <OverviewTile href="/tickets?tab=Overdue" icon={IconClockExclamation} value={data.overdue} label="Overdue" />
        </div>
      </section>

      <div className="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-[minmax(0,9fr)_minmax(0,11fr)]">
        <Panel title="Active tickets by agent">
          <Ring slices={agentSlices(month.agents)} label="Active tickets by agent" unit="active" />
        </Panel>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <StatCard title="New tickets" value={month.created} now={month.created} before={month.createdBefore} note="Last 30 days, against the 30 before" />
          <StatCard title="Resolved" value={month.resolved} now={month.resolved} before={month.resolvedBefore} goodWhen="up" note="Last 30 days, against the 30 before" />
          <StatCard title="Resolved in time" value={formatPercent(month.slaMet, month.resolved)} note={`${month.slaMet} of ${month.resolved} met their deadline`} />
          <StatCard title="Average time to resolve" value={month.averageResolveMinutes === null ? "–" : formatDuration(month.averageResolveMinutes)} note="Last 30 days, not counting paused time" />
        </div>
      </div>

      <div className="grid grid-cols-[minmax(0,1fr)] gap-4 xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <section aria-label="Month by month" className="rounded-2xl border border-border bg-card shadow-[0_1px_2px_rgb(0_0_0/0.03)]">
          <PairedBarChart
            title="Month by month"
            data={months}
            series={[
              { key: "created", label: "Created", color: "var(--chart-1)" },
              { key: "resolved", label: "Resolved", color: "var(--chart-2)" },
            ]}
            barWidth={9}
            height={220}
            className="rounded-none border-0 bg-transparent shadow-none"
          />
          <dl className="grid grid-cols-2 gap-4 border-t border-border px-5 py-4">
            <div><dd className="text-lg font-semibold tabular-nums">{yearCreated}</dd><dt className="text-xs text-muted-foreground">Created in 12 months</dt></div>
            <div><dd className="text-lg font-semibold tabular-nums">{yearResolved}</dd><dt className="text-xs text-muted-foreground">Resolved in 12 months</dt></div>
          </dl>
        </section>
        <Panel title="New tickets by category" actions={<span className="text-xs text-muted-foreground">Last 30 days</span>} className="flex flex-col [&>div:last-child]:my-auto">
          <Ring slices={categorySlices(month.categories)} label="New tickets by category" variant="blocks" unit="new" />
        </Panel>
      </div>

      <Panel title={<span className="flex items-center gap-2"><IconAlertTriangle className="size-4 text-muted-foreground" aria-hidden /> Closest to their deadline</span>} actions={<Link href="/tickets?sort=due" className={buttonVariants({ variant: "outline", size: "sm" })}>See all</Link>}>
        {urgent.isError ? <LoadError error={urgent.error} retry={() => urgent.refetch()} /> : urgent.isPending ? <Loading rows={5} /> : (
          <ul className="divide-y divide-border">
            {urgent.data.items.length === 0 && <li className="py-6 text-center text-muted-foreground">Nothing waiting. Nice.</li>}
            {urgent.data.items.map((t) => (
              <li key={t.id}>
                <Link href={`/tickets/${t.id}`} className="grid grid-cols-[3rem_minmax(0,1fr)_auto] items-center gap-3 rounded-lg px-2 py-2.5 text-[13px] outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring sm:grid-cols-[3rem_minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)_5rem_8.5rem]">
                  <span className="text-muted-foreground tabular-nums">{t.number}</span>
                  <span className="truncate font-medium">{t.subject}</span>
                  <span className="truncate text-muted-foreground max-sm:hidden">{t.company ?? t.customer}</span>
                  <span className="truncate max-sm:hidden">{t.assignee ?? <span className="text-muted-foreground">Unassigned</span>}</span>
                  <PriorityLabel priority={t.priority} className="max-sm:hidden" />
                  <SlaBadge ticket={t} />
                </Link>
              </li>
            ))}
          </ul>
        )}
      </Panel>
    </Page>
  );
}
