"use client";

import { useInfiniteQuery } from "@tanstack/react-query";
import { IconPencil, IconPlus } from "@tabler/icons-react";
import { LoadError, Loading } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import {
  Timeline, TimelineConnector, TimelineContent, TimelineHeader, TimelineItem, TimelineMarker, TimelineRail, TimelineTime, TimelineTitle,
} from "@/components/overtrue/event-timeline";
import { useNames } from "@/hooks/use-names";
import { api, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys } from "@/lib/queries";
import type { AuditEntry } from "@/lib/types";

const names: Record<string, string> = {
  Status: "status", Priority: "priority", AssigneeId: "assignee", TeamId: "team", CategoryId: "category", CustomerId: "customer",
  CompanyId: "company", Channel: "channel", Subject: "subject", Description: "description", Tags: "tags", MergedIntoId: "merged into",
};

/** Who changed what on this ticket, newest first. It comes from the audit trail. */
export function Activity({ ticketId }: { ticketId: string }) {
  const nameOf = useNames();
  const activity = useInfiniteQuery({
    queryKey: keys.activity(ticketId),
    initialPageParam: 1,
    queryFn: ({ pageParam }) => get(api.GET("/api/v1/tickets/{id}/activity", { params: { path: { id: ticketId }, query: { page: pageParam } } })),
    getNextPageParam: (last) => (last.page * last.pageSize < last.total ? last.page + 1 : undefined),
  });

  /** The trail stores IDs, so swap in the names people know. */
  const show = (column: string, value: unknown) => {
    if (value === null || value === undefined || value === "") return "nothing";
    if (Array.isArray(value)) return value.length ? value.join(", ") : "nothing";
    if (column.endsWith("Id")) return nameOf(String(value)) ?? "another one";
    return String(value);
  };

  if (activity.isError) return <LoadError error={activity.error} retry={() => activity.refetch()} />;
  if (activity.isPending) return <Loading />;
  const entries = activity.data.pages.flatMap((p) => p.items as AuditEntry[]);

  return (
    <div className="grid gap-4">
      <Timeline aria-label="Activity">
        {entries.map((entry) => (
          <TimelineItem key={entry.id}>
            <TimelineRail>
              <TimelineMarker>{entry.type === "Create" ? <IconPlus aria-hidden /> : <IconPencil aria-hidden />}</TimelineMarker>
              <TimelineConnector />
            </TimelineRail>
            <TimelineContent>
              <TimelineHeader>
                <TimelineTitle>
                  {entry.userName ?? "The system"} {entry.type === "Create" ? "created the ticket" : "made a change"}
                </TimelineTitle>
                <TimelineTime dateTime={entry.dateUtc}>{formatDateTime(entry.dateUtc)}</TimelineTime>
              </TimelineHeader>
              {entry.type === "Update" && (
                <ul className="grid gap-0.5 text-[13px] text-muted-foreground">
                  {entry.changedColumns.map((column) => (
                    <li key={column} className="[overflow-wrap:anywhere]">
                      {column === "Description" ? "Changed the description" : (
                        <>
                          {names[column] ? names[column][0].toUpperCase() + names[column].slice(1) : column}: {show(column, entry.oldValues[column])} → <span className="text-foreground">{show(column, entry.newValues[column])}</span>
                        </>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </TimelineContent>
          </TimelineItem>
        ))}
      </Timeline>
      {activity.hasNextPage && (
        <Button variant="outline" className="justify-self-start" loading={activity.isFetchingNextPage} onClick={() => activity.fetchNextPage()}>Show older</Button>
      )}
    </div>
  );
}
