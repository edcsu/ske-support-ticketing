"use client";

import { useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconBook2, IconLock, IconMessage2, IconSend } from "@tabler/icons-react";
import { FormError, Textarea } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { StretchTabs } from "@/components/glint/stretch-tabs";
import { MultiSelect } from "@/components/overtrue/multi-select";
import { api, errorText, get } from "@/lib/api";
import { keys, useFeature, useLookups, useMe, useRefreshTickets, useStaff } from "@/lib/queries";
import type { TicketDetails } from "@/lib/types";
import { cn } from "@/lib/utils";

const kinds = ["Reply", "Internal note"];

export function ReplyBox({ ticket }: { ticket: TicketDetails }) {
  const client = useQueryClient();
  const refresh = useRefreshTickets();
  const { data: me } = useMe();
  const { data: lookups } = useLookups();
  const { data: staff = [] } = useStaff();
  const hasArticles = useFeature("knowledge-base");
  const box = useRef<HTMLTextAreaElement>(null);
  const [kind, setKind] = useState(kinds[0]);
  const [body, setBody] = useState("");
  const [mentionedIds, setMentioned] = useState<string[]>([]);
  const isInternal = kind === kinds[1];

  const articles = useQuery({
    queryKey: [...keys.articles, "public"],
    queryFn: () => get(api.GET("/api/v1/articles")),
    select: (all) => all.filter((a) => a.isPublished && a.audience === "Everyone"),
    enabled: !!hasArticles,
  });

  const send = useMutation({
    mutationFn: () =>
      get(api.POST("/api/v1/tickets/{id}/replies", {
        params: { path: { id: ticket.id } },
        body: { ticketId: ticket.id, body: body.trim(), isInternal, mentionedIds: isInternal ? mentionedIds : [] },
      })),
    onSuccess: (comment) => {
      setBody("");
      setMentioned([]);
      // Show it right away. The refresh brings the rest, like a new status.
      client.setQueryData<TicketDetails>(keys.ticket(ticket.id), (t) => t && { ...t, comments: [...t.comments, comment] });
      refresh();
    },
  });

  /** Puts text where the cursor is. */
  const insert = (text: string) => {
    const at = box.current?.selectionStart ?? body.length;
    const before = body.slice(0, at);
    const gap = before && !/\s$/.test(before) ? " " : "";
    setBody(before + gap + text + body.slice(at));
    box.current?.focus();
  };
  const fill = (text: string) =>
    text
      .replaceAll("{customer}", ticket.customer.name.split(" ")[0])
      .replaceAll("{number}", String(ticket.number))
      .replaceAll("{agent}", me?.name ?? "");

  if (ticket.mergedInto || ticket.status === "Closed") {
    return (
      <p className="rounded-xl bg-muted px-4 py-3 text-[13px] text-muted-foreground">
        {ticket.mergedInto ? "This ticket was merged, so carry on in the main one." : "This ticket is closed. Move it back to Open to reply."}
      </p>
    );
  }

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault();
        if (body.trim() && !send.isPending) send.mutate();
      }}
      className={cn("grid grid-cols-[minmax(0,1fr)] gap-3 rounded-2xl border border-border p-3", isInternal && "border-amber-300/70 bg-amber-50/60 dark:border-amber-400/25 dark:bg-amber-400/5")}
    >
      <div className="flex flex-wrap items-center gap-2">
        <StretchTabs label="Kind of message" options={kinds} value={kind} onChange={setKind} className="[&_button]:h-7 [&_button]:px-3 [&_button]:text-[13px]" />
        <div className="ml-auto flex gap-1.5">
          {!!lookups?.savedReplies.length && (
            <DropdownMenu>
              <DropdownMenuTrigger className="h-8 rounded-full px-3 text-[13px]"><IconMessage2 aria-hidden /> Saved replies</DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="max-h-72 overflow-y-auto">
                {lookups.savedReplies.map((r) => <DropdownMenuItem key={r.id} onSelect={() => insert(fill(r.body))}>{r.title}</DropdownMenuItem>)}
              </DropdownMenuContent>
            </DropdownMenu>
          )}
          {!!articles.data?.length && (
            <DropdownMenu>
              <DropdownMenuTrigger className="h-8 rounded-full px-3 text-[13px]"><IconBook2 aria-hidden /> Articles</DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="max-h-72 max-w-80 overflow-y-auto">
                <DropdownMenuLabel>Drop in a link</DropdownMenuLabel>
                {articles.data.map((a) => (
                  <DropdownMenuItem key={a.id} onSelect={() => insert(`${a.title}: ${window.location.origin}/portal/help/${a.slug}`)}>{a.title}</DropdownMenuItem>
                ))}
              </DropdownMenuContent>
            </DropdownMenu>
          )}
        </div>
      </div>
      <FormError>{send.isError && errorText(send.error)}</FormError>
      <Textarea
        ref={box}
        aria-label={isInternal ? "Internal note" : "Reply"}
        value={body}
        onChange={(e) => setBody(e.target.value)}
        onKeyDown={(e) => {
          if (e.key === "Enter" && (e.metaKey || e.ctrlKey)) e.currentTarget.form?.requestSubmit();
        }}
        placeholder={isInternal ? "Only staff can see this" : `Write to ${ticket.customer.name}`}
        maxLength={20_000}
      />
      {isInternal && (
        <MultiSelect
          aria-label="Mention people"
          placeholder="Mention someone to let them know"
          options={staff.filter((s) => s.isActive && s.id !== me?.id).map((s) => ({ value: s.id, label: s.name }))}
          value={mentionedIds}
          onValueChange={setMentioned}
        />
      )}
      <div className="flex items-center justify-between gap-3">
        <p className="text-xs text-muted-foreground">
          {isInternal ? <span className="inline-flex items-center gap-1"><IconLock className="size-3.5" aria-hidden /> The customer won&apos;t see this</span> : "Ctrl+Enter sends"}
        </p>
        <Button type="submit" startIcon={<IconSend />} loading={send.isPending} disabled={!body.trim()}>
          {isInternal ? "Add note" : "Send reply"}
        </Button>
      </div>
    </form>
  );
}
