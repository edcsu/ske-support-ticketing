"use client";

import { useState } from "react";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { PageHeader } from "@/components/overtrue/page-header";
import { TicketForm } from "@/components/tickets/ticket-form";
import { useTicket } from "@/lib/queries";
import type { TicketDetails } from "@/lib/types";

export function EditTicket({ id }: { id: string }) {
  const { data, error, isFetchedAfterMount, refetch } = useTicket(id);
  // Start from one fresh copy and stick with it. If someone else saves meanwhile,
  // the version won't match and the API says so, rather than us overwriting them.
  const [start, setStart] = useState<TicketDetails>();
  if (data && isFetchedAfterMount && !start) setStart(data);

  if (error && !start) return <Page className="max-w-xl pt-16"><LoadError error={error} retry={() => refetch()} /></Page>;
  return (
    <Page className="max-w-6xl">
      <PageHeader title={start ? `Edit ticket ${start.number}` : "Edit ticket"} />
      {start ? <TicketForm ticket={start} /> : <Loading rows={8} />}
    </Page>
  );
}
