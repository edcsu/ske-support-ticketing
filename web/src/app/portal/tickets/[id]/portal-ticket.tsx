"use client";

import { useState } from "react";
import Link from "next/link";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconChevronRight } from "@tabler/icons-react";
import { FormError, LoadError, Loading, Page, Panel, Textarea } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { StarRate } from "@/components/glint/star-rate";
import { StatusBadge } from "@/components/tickets/badges";
import { Conversation } from "@/components/tickets/conversation";
import { DocumentsPanel } from "@/components/tickets/documents-panel";
import { api, errorText, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys, useFeature } from "@/lib/queries";

function RatingPanel({ ticketId }: { ticketId: string }) {
  const client = useQueryClient();
  const key = keys.rating(ticketId);
  const { data } = useQuery({ queryKey: key, queryFn: () => get(api.GET("/api/v1/tickets/{id}/rating", { params: { path: { id: ticketId } } })) });
  const [stars, setStars] = useState(0);
  const [comment, setComment] = useState("");
  const send = useMutation({
    mutationFn: () => get(api.POST("/api/v1/portal/tickets/{id}/rating", { params: { path: { id: ticketId } }, body: { ticketId, stars, comment: comment.trim() || null } })),
    onSettled: () => client.invalidateQueries({ queryKey: key }),
  });
  if (!data) return null;
  if (data.rating) {
    return (
      <Panel title="Thanks for your rating">
        <StarRate key="given" readOnly defaultValue={data.rating.stars} label="Your rating" size={22} />
        {data.rating.comment && <p className="mt-2 text-[13px] text-muted-foreground">{data.rating.comment}</p>}
      </Panel>
    );
  }
  return (
    <Panel title="How did we do?">
      <form className="grid gap-3" onSubmit={(e) => { e.preventDefault(); send.mutate(); }}>
        <FormError>{send.isError && errorText(send.error)}</FormError>
        <StarRate half={false} onChange={setStars} label="Your rating" />
        <Textarea aria-label="Anything to add?" placeholder="Anything to add?" value={comment} onChange={(e) => setComment(e.target.value)} maxLength={1000} className="min-h-20" />
        <Button type="submit" size="sm" className="justify-self-start" disabled={!stars} loading={send.isPending}>Send rating</Button>
      </form>
    </Panel>
  );
}

function ReplyForm({ ticketId, isResolved }: { ticketId: string; isResolved: boolean }) {
  const client = useQueryClient();
  const [body, setBody] = useState("");
  const send = useMutation({
    mutationFn: () => get(api.POST("/api/v1/portal/tickets/{id}/replies", { params: { path: { id: ticketId } }, body: { body } })),
    onSuccess: () => {
      setBody("");
      return client.invalidateQueries({ queryKey: keys.portal });
    },
  });
  return (
    <Panel>
      <form className="grid gap-3" onSubmit={(e) => { e.preventDefault(); send.mutate(); }}>
        <FormError>{send.isError && errorText(send.error)}</FormError>
        <Textarea aria-label="Your reply" placeholder="Write a reply" value={body} onChange={(e) => setBody(e.target.value)} maxLength={20_000} />
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="text-xs text-muted-foreground">{isResolved && "Still not right? Replying opens this ticket again."}</p>
          <Button type="submit" disabled={!body.trim()} loading={send.isPending}>Send reply</Button>
        </div>
      </form>
    </Panel>
  );
}

export function PortalTicketScreen({ id }: { id: string }) {
  const hasRating = useFeature("feedback");
  const ticket = useQuery({
    queryKey: [...keys.portal, "ticket", id],
    queryFn: () => get(api.GET("/api/v1/portal/tickets/{id}", { params: { path: { id } } })),
    refetchInterval: 60_000,
  });
  if (ticket.isError) return <Page className="max-w-xl pt-10"><LoadError error={ticket.error} retry={() => ticket.refetch()} /></Page>;
  if (ticket.isPending) return <Page className="max-w-5xl"><Loading rows={8} /></Page>;
  const t = ticket.data;
  const isDone = t.status === "Resolved" || t.status === "Closed";

  return (
    <Page className="max-w-5xl">
      <nav aria-label="Breadcrumb" className="flex items-center gap-1.5 text-[13px] text-muted-foreground">
        <Link href="/portal" className="hover:text-foreground">Tickets</Link>
        <IconChevronRight className="size-3.5" aria-hidden />
        <span aria-current="page" className="text-foreground">#{t.number}</span>
      </nav>
      <div>
        <div className="flex flex-wrap items-center gap-3">
          <h1 className="text-2xl leading-8 font-medium tracking-tight [overflow-wrap:anywhere]">{t.subject}</h1>
          <StatusBadge status={t.status} />
        </div>
        <p className="mt-1 text-[13px] text-muted-foreground">{t.category} · Sent by {t.raisedBy} on {formatDateTime(t.createdAtUtc)}</p>
      </div>
      {t.mergedIntoNumber && (
        <p className="rounded-xl border border-border bg-card px-4 py-3">This was merged into <Link href={`/portal/tickets/${t.mergedIntoId}`} className="text-primary underline underline-offset-4">ticket {t.mergedIntoNumber}</Link>. We&apos;ll carry on there.</p>
      )}
      <div className="grid grid-cols-[minmax(0,1fr)] items-start gap-4 lg:grid-cols-[minmax(0,1fr)_320px]">
        <div className="grid grid-cols-[minmax(0,1fr)] gap-4">
          <Conversation messages={[
            { id: t.id, author: t.raisedBy, body: t.description, at: t.createdAtUtc, fromStaff: false },
            ...t.replies.map((r) => ({ id: r.id, author: r.authorName, body: r.body, at: r.createdAtUtc, fromStaff: r.fromStaff })),
          ]} />
          {t.canReply ? <ReplyForm ticketId={t.id} isResolved={t.status === "Resolved"} /> : !t.mergedIntoNumber && (
            <Panel className="text-center text-muted-foreground">This ticket is closed. <Link href="/portal/tickets/new" className="text-primary underline underline-offset-4">Open a new one</Link> if you need us.</Panel>
          )}
        </div>
        <div className="grid grid-cols-[minmax(0,1fr)] gap-4">
          {isDone && hasRating && !t.mergedIntoNumber && <RatingPanel ticketId={t.id} />}
          <DocumentsPanel ticketId={t.id} isStaff={false} canAdd={t.canReply} />
        </div>
      </div>
    </Page>
  );
}
