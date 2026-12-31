"use client";

import { useState } from "react";
import Link from "next/link";
import { useMutation, useQuery } from "@tanstack/react-query";
import { IconEye, IconEyeOff, IconGitMerge, IconLink, IconX } from "@tabler/icons-react";
import { FormError, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { StarRate } from "@/components/glint/star-rate";
import { useToast } from "@/components/glint/toast";
import { DetailList } from "@/components/overtrue/detail-list";
import { MultiSelect } from "@/components/overtrue/multi-select";
import { api, errorText, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys, useFeature, useLookups, useMe, useRefreshTickets, useStaff, useTeams } from "@/lib/queries";
import { priorities, type TicketDetails, type TicketPriority, type TicketStatus } from "@/lib/types";
import { ChannelLabel, Person, SlaBadge, StatusBadge, priorityLook, statusLook } from "./badges";
import { useUpdateTickets } from "./bulk-bar";

const nobody = "none";
const small = "max-w-none [&_button]:h-9";

function Rating({ ticketId }: { ticketId: string }) {
  const { data } = useQuery({
    queryKey: keys.rating(ticketId),
    queryFn: () => get(api.GET("/api/v1/tickets/{id}/rating", { params: { path: { id: ticketId } } })),
  });
  if (!data?.rating) return null;
  return (
    <Panel title="Customer rating">
      <StarRate key={data.rating.stars} defaultValue={data.rating.stars} readOnly size={20} label="Rating" />
      {data.rating.comment && <p className="mt-2 text-[13px] whitespace-pre-wrap text-muted-foreground">“{data.rating.comment}”</p>}
    </Panel>
  );
}

/** Asks for a ticket number, to link to it or merge into it. */
function NumberDialog({ title, description, action, open, onClose, run }: {
  title: string;
  description: string;
  action: string;
  open: boolean;
  onClose: () => void;
  run: (number: number) => Promise<unknown>;
}) {
  const [text, setText] = useState("");
  const job = useMutation({ mutationFn: run });
  const number = Number(text.replace("#", "").trim());
  const close = () => {
    setText("");
    job.reset();
    onClose();
  };
  return (
    <Dialog open={open} onOpenChange={(o) => !o && close()}>
      <DialogContent>
        <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); if (number > 0) job.mutate(number, { onSuccess: close }); }}>
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
            <DialogDescription>{description}</DialogDescription>
          </DialogHeader>
          <FormError>{job.isError && errorText(job.error)}</FormError>
          <Input aria-label="Ticket number" value={text} onChange={(e) => setText(e.target.value)} inputMode="numeric" placeholder="1042" autoFocus />
          <DialogFooter>
            <Button variant="outline" onClick={close}>Cancel</Button>
            <Button type="submit" loading={job.isPending} disabled={!(number > 0)}>{action}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

/** Quick changes and the facts about a ticket. Each change saves straight away. */
export function SidePanel({ ticket }: { ticket: TicketDetails }) {
  const update = useUpdateTickets();
  const refresh = useRefreshTickets();
  const { toast } = useToast();
  const { data: me } = useMe();
  const { data: staff = [] } = useStaff();
  const { data: teams = [] } = useTeams();
  const { data: lookups } = useLookups();
  const hasFeedback = useFeature("feedback");
  const [asking, setAsking] = useState<"link" | "merge" | null>(null);

  const merged = !!ticket.mergedInto;
  const busy = update.isPending || merged;
  const save = (change: Omit<Parameters<typeof update.mutate>[0], "ids">) => update.mutate({ ids: [ticket.id], ...change });
  const path = { params: { path: { id: ticket.id } } };
  const watching = !!me && ticket.watcherIds.includes(me.id);
  const nameOf = (id: string) => staff.find((s) => s.id === id)?.name ?? "Someone who left";

  const watch = useMutation({
    mutationFn: () => get(watching ? api.DELETE("/api/v1/tickets/{id}/watch", path) : api.PUT("/api/v1/tickets/{id}/watch", path)),
    onSettled: refresh,
    onError: (error) => toast({ title: "Couldn't change that", description: errorText(error), variant: "error" }),
  });
  const unlink = useMutation({
    mutationFn: (otherId: string) => get(api.DELETE("/api/v1/tickets/{id}/links/{otherId}", { params: { path: { id: ticket.id, otherId } } })),
    onSettled: refresh,
    onError: (error) => toast({ title: "Couldn't remove the link", description: errorText(error), variant: "error" }),
  });

  // Keep the person who holds it in the list, even if they've since left.
  const people = staff.filter((s) => s.isActive || s.id === ticket.assigneeId);
  const statusIcon = (s: TicketStatus) => { const Icon = statusLook[s].icon; return <Icon />; };
  const priorityIcon = (p: TicketPriority) => { const Icon = priorityLook[p].icon; return <Icon />; };

  return (
    <aside aria-label="Ticket details" className="grid content-start gap-4">
      <Panel title="Details" actions={<SlaBadge ticket={ticket} />}>
        <div className="grid gap-3.5 [&_label]:text-xs [&_label]:font-medium [&_label]:text-muted-foreground">
          <div className="grid gap-1.5">
            <label htmlFor="t-status">Status</label>
            <Select id="t-status" className={small} disabled={busy} value={ticket.status} onValueChange={(v) => save({ status: v as TicketStatus })}
              options={[ticket.status, ...ticket.canMoveTo].map((s) => ({ value: s, label: s, icon: statusIcon(s) }))} />
          </div>
          <div className="grid gap-1.5">
            <label htmlFor="t-priority">Priority</label>
            <Select id="t-priority" className={small} disabled={busy} value={ticket.priority} onValueChange={(v) => save({ priority: v as TicketPriority })}
              options={priorities.map((p) => ({ value: p, label: p, icon: priorityIcon(p) }))} />
          </div>
          <div className="grid gap-1.5">
            <label htmlFor="t-assignee">Assignee</label>
            <Select id="t-assignee" className={small} disabled={busy} value={ticket.assigneeId ?? nobody} onValueChange={(v) => save({ setAssignee: true, assigneeId: v === nobody ? null : v })}
              options={[{ value: nobody, label: "Unassigned" }, ...people.map((s) => ({ value: s.id, label: s.name }))]} />
            {me && ticket.assigneeId !== me.id && !merged && (
              <button type="button" disabled={busy} onClick={() => save({ setAssignee: true, assigneeId: me.id })} className="justify-self-start rounded text-xs text-primary outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring">Take it</button>
            )}
          </div>
          <div className="grid gap-1.5">
            <label htmlFor="t-team">Team</label>
            <Select id="t-team" className={small} disabled={busy} value={ticket.teamId ?? nobody} onValueChange={(v) => save({ setTeam: true, teamId: v === nobody ? null : v })}
              options={[{ value: nobody, label: "No team" }, ...teams.map((t) => ({ value: t.id, label: t.name }))]} />
          </div>
          <div className="grid gap-1.5">
            <span className="text-xs font-medium text-muted-foreground">Tags</span>
            <MultiSelect aria-label="Tags" creatable placeholder="Add a tag" disabled={merged} value={ticket.tags} onValueChange={(tags) => save({ tags })}
              options={[...new Set([...(lookups?.tags ?? []), ...ticket.tags])].map((t) => ({ value: t, label: t }))} />
          </div>
        </div>
        <DetailList
          divided
          className="mt-5 border-t border-border pt-4"
          items={[
            { id: "category", label: "Category", value: ticket.category },
            { id: "channel", label: "Channel", value: <ChannelLabel channel={ticket.channel} /> },
            { id: "created", label: "Created", value: formatDateTime(ticket.createdAtUtc) },
            { id: "due", label: "Due", value: ticket.pausedAtUtc && !ticket.resolvedAtUtc ? "Clock is paused" : formatDateTime(ticket.dueAtUtc) },
            { id: "first", label: "First reply", value: ticket.firstReplyAtUtc ? formatDateTime(ticket.firstReplyAtUtc) : "Not yet" },
            ...(ticket.resolvedAtUtc ? [{ id: "resolved", label: "Resolved", value: formatDateTime(ticket.resolvedAtUtc) }] : []),
          ]}
        />
      </Panel>

      <Panel title="Customer">
        <Person name={ticket.customer.name} detail={ticket.customer.company} />
        <div className="mt-3 grid gap-1 text-[13px] [overflow-wrap:anywhere]">
          <a href={`mailto:${ticket.customer.email}`} className="text-primary hover:underline">{ticket.customer.email}</a>
          {ticket.customer.phone && <a href={`tel:${ticket.customer.phone}`} className="text-primary hover:underline">{ticket.customer.phone}</a>}
          <Link href={`/tickets?tab=All&customer=${ticket.customer.id}`} className="text-muted-foreground hover:text-foreground hover:underline">See all their tickets</Link>
        </div>
      </Panel>

      {hasFeedback && <Rating ticketId={ticket.id} />}

      <Panel title="Watching" actions={
        <Button size="sm" variant="outline" loading={watch.isPending} startIcon={watching ? <IconEyeOff /> : <IconEye />} onClick={() => watch.mutate()}>{watching ? "Stop" : "Watch"}</Button>
      }>
        {ticket.watcherIds.length ? (
          <ul className="grid gap-2 text-[13px]">{ticket.watcherIds.map((id) => <li key={id}><Person name={nameOf(id)} /></li>)}</ul>
        ) : <p className="text-[13px] text-muted-foreground">Nobody yet. Watch it to hear about changes.</p>}
      </Panel>

      <Panel title="Related tickets" actions={!merged && (
        <span className="flex gap-1.5">
          <Button size="sm" variant="outline" startIcon={<IconLink />} onClick={() => setAsking("link")}>Link</Button>
          <Button size="sm" variant="outline" startIcon={<IconGitMerge />} onClick={() => setAsking("merge")}>Merge</Button>
        </span>
      )}>
        {ticket.links.length ? (
          <ul className="grid gap-1">
            {ticket.links.map((l) => (
              <li key={l.id} className="flex items-center gap-2 text-[13px]">
                <Link href={`/tickets/${l.id}`} className="min-w-0 flex-1 truncate hover:underline"><span className="text-muted-foreground">#{l.number}</span> {l.subject}</Link>
                <StatusBadge status={l.status} />
                <button type="button" aria-label={`Remove link to ${l.number}`} disabled={unlink.isPending} onClick={() => unlink.mutate(l.id)} className="grid size-7 shrink-0 place-items-center rounded-full text-muted-foreground outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"><IconX className="size-3.5" aria-hidden /></button>
              </li>
            ))}
          </ul>
        ) : <p className="text-[13px] text-muted-foreground">None linked.</p>}
      </Panel>

      <NumberDialog open={asking === "link"} onClose={() => setAsking(null)} title="Link a ticket" action="Link" description="Type the number of a ticket that goes with this one."
        run={(otherNumber) => get(api.POST("/api/v1/tickets/{id}/links", { ...path, body: { ticketId: ticket.id, otherNumber } })).then(refresh)} />
      <NumberDialog open={asking === "merge"} onClose={() => setAsking(null)} title={`Merge #${ticket.number} into another`} action="Merge"
        description="The replies, notes and files move over, and this ticket closes. You can't undo it. Both must be from the same customer."
        run={async (intoNumber) => {
          const main = await get(api.POST("/api/v1/tickets/{id}/merge", { ...path, body: { ticketId: ticket.id, intoNumber } }));
          toast({ title: `Merged into #${main.number}`, variant: "success" });
          await refresh();
        }} />
    </aside>
  );
}
