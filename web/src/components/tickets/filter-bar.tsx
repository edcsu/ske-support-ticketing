"use client";

import { useEffect, useRef, useState, type ReactNode } from "react";
import { IconAdjustmentsHorizontal, IconChevronDown, IconSearch, IconX } from "@tabler/icons-react";
import { DropdownMenu, DropdownMenuCheckboxItem, DropdownMenuContent, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { DateRangePicker, formatDateRange } from "@/components/overtrue/date-range-picker";
import { fromDateKey, toDateKey } from "@/lib/format";
import { useLookups, useStaff, useTeams } from "@/lib/queries";
import { hasFilters, listFilters, type ListFilter } from "@/lib/ticket-filters";
import { channels, priorities, statuses } from "@/lib/types";
import { cn } from "@/lib/utils";
import { PriorityLabel, StatusBadge } from "./badges";

type Change = (edit: (params: URLSearchParams) => void) => void;

const rareFilters: ListFilter[] = ["category", "team", "tag"];

const pill = "h-9 rounded-full px-3.5 text-[13px] gap-1.5";

/** One pill that opens a list of tick boxes. */
function PickMany({ label, options, chosen, onChange }: {
  label: string;
  options: { value: string; label: ReactNode }[];
  chosen: string[];
  onChange: (values: string[]) => void;
}) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger className={cn(pill, chosen.length > 0 && "border-primary/40 bg-primary/5")}>
        {label}
        {chosen.length > 0 && (
          <span className="grid h-4.5 min-w-4.5 place-items-center rounded-full bg-primary px-1 text-[11px] text-primary-foreground tabular-nums">
            {chosen.length}
          </span>
        )}
        <IconChevronDown className="size-3.5! text-muted-foreground" aria-hidden />
      </DropdownMenuTrigger>
      <DropdownMenuContent className="max-h-80 min-w-48 overflow-y-auto">
        {options.map((o) => (
          <DropdownMenuCheckboxItem
            key={o.value}
            checked={chosen.includes(o.value)}
            onCheckedChange={(on) => onChange(on ? [...chosen, o.value] : chosen.filter((v) => v !== o.value))}
          >
            {o.label}
          </DropdownMenuCheckboxItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

/** Waits until you stop typing before it searches. */
function SearchText({ value, onChange }: { value: string; onChange: (text: string) => void }) {
  const [text, setText] = useState(value);
  const [seen, setSeen] = useState(value);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  // The address changed from outside, like the back button or a saved view.
  if (value !== seen) {
    setSeen(value);
    if (value !== text.trim()) setText(value);
  }
  useEffect(() => () => clearTimeout(timer.current), []);

  const type = (next: string) => {
    setText(next);
    clearTimeout(timer.current);
    timer.current = setTimeout(() => onChange(next.trim()), 300);
  };
  return (
    <label className="flex h-9 min-w-40 flex-1 items-center gap-2 rounded-full bg-muted px-3.5 focus-within:ring-[3px] focus-within:ring-ring/30">
      <IconSearch className="size-4 shrink-0 text-muted-foreground" aria-hidden />
      <span className="sr-only">Search tickets</span>
      <input
        type="search"
        value={text}
        onChange={(e) => type(e.target.value)}
        placeholder="Search tickets"
        className="min-w-0 flex-1 bg-transparent text-[13px] outline-none placeholder:text-muted-foreground"
      />
    </label>
  );
}

/** The search box and filter pills. `start` sits before the search box, on the same line. */
export function FilterBar({ params, change, start }: { params: URLSearchParams; change: Change; start?: ReactNode }) {
  const { data: staff = [] } = useStaff();
  const { data: teams = [] } = useTeams();
  const { data: lookups } = useLookups();

  const pick = (key: ListFilter, label: string, options: { value: string; label: ReactNode }[]) =>
    options.length > 0 && (
      <PickMany
        label={label}
        options={options}
        chosen={params.getAll(key)}
        onChange={(values) =>
          change((p) => {
            p.delete(key);
            values.forEach((v) => p.append(key, v));
          })
        }
      />
    );

  // The less used ones stay tucked away until you ask for them, or have one switched on.
  const [showMore, setShowMore] = useState(false);
  const more = showMore || rareFilters.some((key) => params.has(key));

  const from = params.get("from");
  const to = params.get("to");
  const range = from && to ? { from: fromDateKey(from), to: fromDateKey(to) } : null;

  return (
    <div className="flex min-w-0 flex-wrap items-center gap-2">
      <div className={cn("flex min-w-0 flex-1 flex-wrap items-center gap-2", start && "basis-full")}>
        {start}
        <SearchText value={params.get("q") ?? ""} onChange={(q) => change((p) => (q ? p.set("q", q) : p.delete("q")))} />
      </div>
      <div className="flex min-w-0 flex-wrap items-center gap-2">
      {pick("status", "Status", statuses.map((s) => ({ value: s, label: <StatusBadge status={s} /> })))}
      {pick("priority", "Priority", priorities.map((p) => ({ value: p, label: <PriorityLabel priority={p} /> })))}
      {pick("agent", "Agent", [
        { value: "me", label: "Me" },
        { value: "none", label: "Unassigned" },
        ...staff.filter((s) => s.isActive).map((s) => ({ value: s.id, label: s.name })),
      ])}
      {pick("channel", "Channel", channels.map((c) => ({ value: c, label: c })))}
      <DateRangePicker
        value={range}
        onChange={(r) =>
          change((p) => {
            p.set("from", toDateKey(r.from));
            p.set("to", toDateKey(r.to));
          })
        }
        locale="en-GB"
        align="end"
        formatLabel={(r) => (r ? formatDateRange(r, "en-GB") : "Date")}
        triggerClassName={cn("h-9 rounded-full px-3.5 text-[13px] font-medium", range && "border-primary/40 bg-primary/5")}
      />
      {more && pick("category", "Category", (lookups?.categories ?? []).map((c) => ({ value: c.id, label: c.name })))}
      {more && pick("team", "Team", teams.map((t) => ({ value: t.id, label: t.name })))}
      {more && pick("tag", "Tag", (lookups?.tags ?? []).map((t) => ({ value: t, label: t })))}
      {!more && (
        <button type="button" onClick={() => setShowMore(true)} className="inline-flex h-9 items-center gap-1.5 rounded-full px-2.5 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/40">
          <IconAdjustmentsHorizontal className="size-4" aria-hidden /> More filters
        </button>
      )}
      {hasFilters(params) && (
        <button
          type="button"
          onClick={() => change((p) => ["q", "from", "to", "customer", ...listFilters].forEach((key) => p.delete(key)))}
          className="inline-flex h-9 items-center gap-1 rounded-full px-2.5 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/40"
        >
          <IconX className="size-3.5" aria-hidden /> Clear
        </button>
      )}
      </div>
    </div>
  );
}
