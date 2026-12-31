"use client";

import Link from "next/link";
import { useQueryClient } from "@tanstack/react-query";
import { Table, type SortState, type TableColumn } from "@/components/glint/table";
import { useNow } from "@/hooks/use-now";
import { api, get } from "@/lib/api";
import { formatAgo, formatDateTime, formatDay } from "@/lib/format";
import { keys } from "@/lib/queries";
import type { TicketRow } from "@/lib/types";
import { Person, PriorityLabel, SlaBadge, StatusBadge } from "./badges";

function SubjectLink({ ticket }: { ticket: TicketRow }) {
  const client = useQueryClient();
  const warmUp = () =>
    client.prefetchQuery({
      queryKey: keys.ticket(ticket.id),
      queryFn: () => get(api.GET("/api/v1/tickets/{id}", { params: { path: { id: ticket.id } } })),
      staleTime: 30_000,
    });
  return (
    <Link
      href={`/tickets/${ticket.id}`}
      onPointerEnter={warmUp}
      className="block max-w-[22rem] truncate rounded font-medium outline-none group-hover/row:text-primary focus-visible:ring-2 focus-visible:ring-ring"
    >
      {ticket.subject}
    </Link>
  );
}

/** "Maya Rodrigues" becomes "Maya R." to keep the column narrow. */
function shortName(name: string | null) {
  if (!name) return null;
  const parts = name.split(" ");
  return parts.length > 1 ? `${parts[0]} ${parts.at(-1)![0]}.` : name;
}

export function TicketTable({ rows, sort, onSortChange, selected, onSelectionChange, empty }: {
  rows: TicketRow[];
  sort: SortState;
  onSortChange: (sort: SortState) => void;
  selected: string[];
  onSelectionChange: (ids: string[]) => void;
  empty: React.ReactNode;
}) {
  const now = useNow();
  const columns: TableColumn<TicketRow>[] = [
    { key: "number", header: "ID", sortable: true, cell: (t) => <span className="text-muted-foreground tabular-nums">{t.number}</span> },
    { key: "subject", header: "Subject", sortable: true, cell: (t) => <SubjectLink ticket={t} /> },
    { key: "customer", header: "Customer", sortable: true, cell: (t) => <Person name={t.customer} detail={t.company} className="max-w-44" /> },
    { key: "assignee", header: "Assignee", cell: (t) => <span title={t.assignee ?? undefined}><Person name={shortName(t.assignee)} /></span> },
    { key: "priority", header: "Priority", sortable: true, cell: (t) => <PriorityLabel priority={t.priority} /> },
    { key: "status", header: "Status", sortable: true, cell: (t) => <StatusBadge status={t.status} /> },
    { key: "created", header: "Created", sortable: true, cell: (t) => <time dateTime={t.createdAtUtc} title={formatDateTime(t.createdAtUtc)} className="text-muted-foreground">{formatDay(t.createdAtUtc)}</time> },
    { key: "updated", header: "Updated", sortable: true, cell: (t) => <time dateTime={t.updatedAtUtc} title={formatDateTime(t.updatedAtUtc)} className="text-muted-foreground tabular-nums">{formatAgo(t.updatedAtUtc, now)}</time> },
    { key: "due", header: "SLA", sortable: true, cell: (t) => <SlaBadge ticket={t} /> },
  ];
  return (
    <Table
      columns={columns}
      rows={rows}
      sort={sort}
      onSortChange={onSortChange}
      selected={selected}
      onSelectionChange={(ids) => onSelectionChange(ids.map(String))}
      rowLabel={(t) => `ticket ${t.number}`}
      stickyHeader={false}
      empty={empty}
    />
  );
}
