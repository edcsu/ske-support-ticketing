"use client";

import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { LoadError, Loading, Panel } from "@/components/app/bits";
import { Pagination } from "@/components/glint/pagination";
import { Select } from "@/components/glint/select";
import { AuditTrail } from "@/components/overtrue/audit-trail";
import { DateRangePicker, type DateRange } from "@/components/overtrue/date-range-picker";
import { useNames } from "@/hooks/use-names";
import { api, get } from "@/lib/api";
import { addDays, formatDateTime } from "@/lib/format";
import { useStaff } from "@/lib/queries";
import type { AuditEntry } from "@/lib/types";

const all = "all";
const kinds = ["Ticket", "Document", "Customer", "Company", "Category", "SlaPolicy", "Tag", "SavedReply", "AppUser", "Team", "Flag", "Rule", "Article"];
const verbs = { Create: "added", Update: "changed", Delete: "deleted" };
/** "SlaPolicy" becomes "sla policy". */
const words = (name: string) => name.replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase();

export function AuditSection() {
  const nameOf = useNames();
  const { data: staff = [] } = useStaff();
  const [entity, setEntity] = useState(all);
  const [userId, setUser] = useState(all);
  const [range, setRange] = useState<DateRange | null>(null);
  const [page, setPage] = useState(1);
  const query = {
    Entity: entity === all ? undefined : entity,
    UserId: userId === all ? undefined : userId,
    From: range?.from.toISOString(),
    To: range ? addDays(range.to, 1).toISOString() : undefined,
    Page: page,
  };
  const audit = useQuery({ queryKey: ["audit", query], queryFn: () => get(api.GET("/api/v1/admin/audit", { params: { query } })), placeholderData: keepPreviousData });

  const show = (value: unknown) => {
    if (value === null || value === undefined || value === "") return "nothing";
    if (typeof value === "string") return nameOf(value) ?? (value.length > 120 ? `${value.slice(0, 120)}…` : value);
    return Array.isArray(value) && value.every((v) => typeof v === "string") ? value.join(", ") || "nothing" : JSON.stringify(value);
  };
  /** The most telling thing we know about a record, so people don't have to read IDs. */
  const target = ({ entityName, newValues, oldValues, entityId }: AuditEntry) => {
    const values = { ...oldValues, ...newValues };
    const label = values.Name ?? values.Title ?? values.FileName ?? values.Subject ?? values.Key ?? nameOf(entityId);
    return `${words(entityName)}${label ? ` "${label}"` : ` ${entityId.slice(0, 8)}`}`;
  };

  return (
    <Panel title="Audit log">
      <div className="mb-5 flex flex-wrap items-center gap-2">
        <Select aria-label="What changed" className="w-44 [&_button]:h-9" value={entity} onValueChange={(v) => { setEntity(v); setPage(1); }} options={[{ value: all, label: "Everything" }, ...kinds.map((k) => ({ value: k, label: words(k)[0].toUpperCase() + words(k).slice(1) }))]} />
        <Select aria-label="Who changed it" className="w-44 [&_button]:h-9" value={userId} onValueChange={(v) => { setUser(v); setPage(1); }} options={[{ value: all, label: "Anyone" }, ...staff.map((s) => ({ value: s.id, label: s.name }))]} />
        <DateRangePicker value={range} onChange={(r) => { setRange(r); setPage(1); }} locale="en-GB" triggerClassName="h-9 text-[13px]" labels={{ placeholder: "Any date" }} />
      </div>
      {audit.isError ? <LoadError error={audit.error} retry={() => audit.refetch()} /> : audit.isPending ? <Loading rows={8} /> : audit.data.total === 0 ? <p className="py-6 text-center text-muted-foreground">Nothing matches.</p> : (
        <div className="grid grid-cols-[minmax(0,1fr)] gap-5">
          <AuditTrail
            events={(audit.data.items as AuditEntry[]).map((entry) => ({
              id: entry.id,
              actor: entry.userName ?? "The system",
              action: verbs[entry.type],
              target: target(entry),
              time: formatDateTime(entry.dateUtc),
              dateTime: entry.dateUtc,
              changes: entry.type === "Update" ? entry.changedColumns.map((c) => ({ field: words(c.replace(/Id$/, "")), before: show(entry.oldValues[c]), after: show(entry.newValues[c]) })) : undefined,
            }))}
          />
          {audit.data.total > audit.data.pageSize && <Pagination total={Math.ceil(audit.data.total / audit.data.pageSize)} page={page} onPageChange={setPage} />}
        </div>
      )}
    </Panel>
  );
}
