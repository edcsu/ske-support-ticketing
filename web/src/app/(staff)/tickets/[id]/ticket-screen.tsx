"use client";

import { useEffect } from "react";
import Link from "next/link";
import { IconArrowRight, IconChevronRight, IconPencil } from "@tabler/icons-react";
import { LoadError, Loading, Page, Panel } from "@/components/app/bits";
import { buttonVariants } from "@/components/glint/button";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/glint/tabs";
import { Activity } from "@/components/tickets/activity";
import { PriorityLabel, StatusBadge } from "@/components/tickets/badges";
import { Conversation } from "@/components/tickets/conversation";
import { DocumentsPanel } from "@/components/tickets/documents-panel";
import { ReplyBox } from "@/components/tickets/reply-box";
import { SidePanel } from "@/components/tickets/side-panel";
import { useTicket } from "@/lib/queries";

export function TicketScreen({ id }: { id: string }) {
  const { data: ticket, error, isPending, refetch } = useTicket(id);
  useEffect(() => {
    if (ticket) document.title = `${ticket.number} ${ticket.subject} · Support Desk`;
  }, [ticket]);

  if (error && !ticket) return <Page className="max-w-xl pt-16"><LoadError error={error} retry={() => refetch()} /></Page>;
  if (isPending) return <Page><Loading rows={8} /></Page>;

  return (
    <Page>
      <div>
        <nav aria-label="Breadcrumb" className="mb-3 flex items-center gap-1.5 text-[13px] text-muted-foreground">
          <Link href="/tickets" className="hover:text-foreground">Tickets</Link>
          <IconChevronRight className="size-3.5" aria-hidden />
          <span aria-current="page" className="text-foreground tabular-nums">{ticket.number}</span>
        </nav>
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h1 className="text-2xl leading-8 font-medium tracking-tight [overflow-wrap:anywhere]">{ticket.subject}</h1>
            <p className="mt-2 flex flex-wrap items-center gap-3 text-[13px] text-muted-foreground">
              <StatusBadge status={ticket.status} />
              <PriorityLabel priority={ticket.priority} />
              <span>{ticket.customer.company ?? ticket.customer.name}</span>
              <span>{ticket.category}</span>
            </p>
          </div>
          {!ticket.mergedInto && (
            <Link href={`/tickets/${id}/edit`} className={buttonVariants({ variant: "outline" })}><IconPencil aria-hidden /> Edit</Link>
          )}
        </div>
      </div>
      {ticket.mergedInto && (
        <p className="flex flex-wrap items-center gap-2 rounded-2xl border border-border bg-card px-4 py-3 text-[13px]">
          This ticket was merged into
          <Link href={`/tickets/${ticket.mergedInto.id}`} className="inline-flex items-center gap-1 font-medium text-primary hover:underline">
            #{ticket.mergedInto.number} {ticket.mergedInto.subject} <IconArrowRight className="size-3.5" aria-hidden />
          </Link>
        </p>
      )}
      <div className="grid grid-cols-[minmax(0,1fr)] items-start gap-4 lg:grid-cols-[minmax(0,1fr)_340px]">
        <div className="grid grid-cols-[minmax(0,1fr)] gap-4">
          <Panel>
            <Tabs defaultValue="conversation" variant="underline">
              <TabsList>
                <TabsTrigger value="conversation">Conversation</TabsTrigger>
                <TabsTrigger value="activity">Activity</TabsTrigger>
              </TabsList>
              <TabsContent value="conversation" className="grid grid-cols-[minmax(0,1fr)] gap-4 pt-2 [&[hidden]]:hidden">
                <Conversation
                  messages={[
                    { id: "start", author: ticket.customer.name, body: ticket.description, at: ticket.createdAtUtc, fromStaff: false },
                    ...ticket.comments.map((c) => ({ id: c.id, author: c.authorName, body: c.body, at: c.createdAtUtc, fromStaff: c.fromStaff, isInternal: c.isInternal })),
                  ]}
                />
                <ReplyBox ticket={ticket} />
              </TabsContent>
              <TabsContent value="activity" className="pt-2"><Activity ticketId={id} /></TabsContent>
            </Tabs>
          </Panel>
          <DocumentsPanel ticketId={id} isStaff canAdd={!ticket.mergedInto} />
        </div>
        <SidePanel ticket={ticket} />
      </div>
    </Page>
  );
}
