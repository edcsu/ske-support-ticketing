"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { LoadError } from "@/components/app/bits";
import { EventCalendar, type EventCalendarRange } from "@/components/overtrue/event-calendar";
import { useTickets, type TicketQuery } from "@/lib/queries";
import { priorities } from "@/lib/types";
import { priorityLook } from "./badges";

const halfHour = 30 * 60_000;

/** Tickets on the day they're due. Pending tickets are left out, because their clock is stopped. */
export function TicketCalendar({ filters }: { filters: TicketQuery }) {
  const router = useRouter();
  const [range, setRange] = useState<EventCalendarRange | null>(null);
  const tickets = useTickets(
    {
      ...filters,
      Status: filters.Status?.length ? filters.Status : ["New", "Open"],
      DueFrom: range?.start.toISOString(),
      DueTo: range?.end.toISOString(),
      Sort: "due",
      pageSize: 200,
    },
    !!range,
  );
  if (tickets.isError) return <LoadError error={tickets.error} retry={() => tickets.refetch()} />;

  const total = tickets.data?.total ?? 0;
  const events = (tickets.data?.items ?? []).map((t) => {
    const due = new Date(t.dueAtUtc);
    return {
      id: t.id,
      title: `${t.number} ${t.subject}`,
      start: due,
      end: new Date(due.getTime() + halfHour),
      color: priorityLook[t.priority].color,
      location: t.company ?? t.customer,
      attendees: t.assignee ? [{ name: t.assignee }] : undefined,
    };
  });

  return (
    <div className="grid gap-3">
      <EventCalendar
        events={events}
        defaultView="month"
        weekStartsOn={1}
        locale="en-GB"
        workingHours={null}
        scrollToHour={8}
        onRangeChange={setRange}
        onEventClick={(event) => router.push(`/tickets/${event.id}`)}
        loading={tickets.isFetching}
        labels={{ noEvents: "Nothing due", noEventsDescription: "No running tickets are due in this stretch." }}
      />
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground">
        {priorities.map((p) => (
          <span key={p} className="inline-flex items-center gap-1.5">
            <span aria-hidden className="size-2 rounded-full" style={{ background: priorityLook[p].color }} />
            {p}
          </span>
        ))}
        <span className="ml-auto">
          {total > 200 ? `Showing the first 200 of ${total}. Use the filters to see the rest.` : "Paused tickets aren't shown, because their clock is stopped."}
        </span>
      </div>
    </div>
  );
}
