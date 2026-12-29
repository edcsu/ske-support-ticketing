"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { Avatar } from "@/components/glint/avatar";
import { KanbanBoard, type KanbanCard, type KanbanColumn } from "@/components/overtrue/kanban-board";
import { LoadError, Loading } from "@/components/app/bits";
import { useTickets, type TicketQuery } from "@/lib/queries";
import { statuses, type TicketRow, type TicketStatus } from "@/lib/types";
import { PriorityLabel, SlaBadge, statusLook } from "./badges";
import { useUpdateTickets } from "./bulk-bar";

const pageSize = 50;

/** The same moves the API allows. The API has the last word. */
const moves: Record<TicketStatus, TicketStatus[]> = {
  New: ["Open"],
  Open: ["Pending", "Resolved"],
  Pending: ["Open"],
  Resolved: ["Closed", "Open"],
  Closed: ["Open"],
};

interface TicketCard extends KanbanCard {
  ticket: TicketRow;
}

function CardBody({ ticket }: { ticket: TicketRow }) {
  return (
    <span className="grid gap-2">
      <span className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
        <span className="min-w-0 truncate">{ticket.company ?? ticket.customer}</span>
        <span className="shrink-0 tabular-nums">#{ticket.number}</span>
      </span>
      <span className="line-clamp-2 text-[13px] leading-5 font-medium">{ticket.subject}</span>
      <span className="flex flex-wrap items-center gap-1.5">
        <span className="inline-flex h-5 items-center rounded-full bg-muted px-2 text-[11px] font-medium">{ticket.category}</span>
        <PriorityLabel priority={ticket.priority} />
      </span>
      <span className="flex h-6 items-center justify-between gap-2">
        <SlaBadge ticket={ticket} />
        {ticket.assignee ? (
          <Avatar name={ticket.assignee} size="sm" title={ticket.assignee} />
        ) : (
          <span className="text-xs text-muted-foreground">Unassigned</span>
        )}
      </span>
    </span>
  );
}

export function TicketBoard({ filters }: { filters: TicketQuery }) {
  const router = useRouter();
  const update = useUpdateTickets();
  // Cards that were just dropped, until the server confirms.
  const [moved, setMoved] = useState<Record<string, TicketStatus>>({});

  const wanted = (status: TicketStatus) => !filters.Status?.length || filters.Status.includes(status);
  const column = (status: TicketStatus) => ({
    ...filters,
    Status: [status],
    // Nearest deadline first. For closed ones, the newest are the ones you look for.
    Sort: status === "Closed" ? "-updated" : "due",
    pageSize,
  });
  const results = {
    New: useTickets(column("New"), wanted("New")),
    Open: useTickets(column("Open"), wanted("Open")),
    Pending: useTickets(column("Pending"), wanted("Pending")),
    Resolved: useTickets(column("Resolved"), wanted("Resolved")),
    Closed: useTickets(column("Closed"), wanted("Closed")),
  };

  const shown = statuses.filter(wanted);
  const failed = shown.map((s) => results[s]).find((r) => r.isError);
  if (failed) return <LoadError error={failed.error} retry={() => failed.refetch()} />;
  if (shown.some((s) => results[s].isPending)) return <Loading rows={8} />;

  const cards: TicketCard[] = shown.flatMap((status) =>
    (results[status].data?.items ?? []).map((ticket) => ({
      id: ticket.id,
      title: `${ticket.number}, ${ticket.subject}`,
      column: moved[ticket.id] ?? status,
      ticket: { ...ticket, status: moved[ticket.id] ?? ticket.status },
    })),
  );
  const columns: KanbanColumn[] = shown.map((status) => ({ id: status, title: status, color: statusLook[status].color }));
  const cut = shown.filter((s) => (results[s].data?.total ?? 0) > pageSize);

  const drop = (id: string, to: TicketStatus) => {
    setMoved((m) => ({ ...m, [id]: to }));
    update.mutate({ ids: [id], status: to }, {
      // By now the lists are fresh, so the card is where the server says.
      onSettled: () => setMoved((m) => Object.fromEntries(Object.entries(m).filter(([key]) => key !== id))),
    });
  };

  return (
    <div className="grid gap-3">
      <KanbanBoard<TicketCard>
        columns={columns}
        cards={cards}
        canMove={(card, from, to) => from.id === to.id || moves[card.ticket.status].includes(to.id as TicketStatus)}
        onMove={(card, from, to) => from !== to && drop(card.id, to as TicketStatus)}
        onCardClick={(card) => router.push(`/tickets/${card.id}`)}
        renderCard={(card) => <CardBody ticket={card.ticket} />}
        columnWidth={208}
        maxHeight="calc(100dvh - 21rem)"
        labels={{ board: "Tickets by status", empty: "No tickets", blocked: "Can't move here" }}
      />
      {cut.length > 0 && (
        <p className="text-xs text-muted-foreground">
          {cut.map((s) => `${s} shows ${pageSize} of ${results[s].data!.total}`).join(". ")}. Use the filters or the list to see the rest.
        </p>
      )}
    </div>
  );
}
