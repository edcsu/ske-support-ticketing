"use client";

import { useDeferredValue, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import { IconArticle, IconSearch, IconUser } from "@tabler/icons-react";
import { StatusBadge } from "@/components/tickets/badges";
import { Command, CommandDialog, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { api, get } from "@/lib/api";
import { useFeature } from "@/lib/queries";

function useSearch(text: string) {
  const q = useDeferredValue(text.trim());
  const hasArticles = useFeature("knowledge-base");
  const enabled = q.length >= 2;
  const tickets = useQuery({
    queryKey: ["search", "tickets", q],
    queryFn: () => get(api.GET("/api/v1/tickets", { params: { query: { Q: q, pageSize: 6 } } })),
    enabled,
  });
  const people = useQuery({
    queryKey: ["search", "people", q],
    queryFn: () => get(api.GET("/api/v1/customers", { params: { query: { Q: q, PageSize: 5 } } })),
    enabled,
  });
  const articles = useQuery({
    queryKey: ["search", "articles", q],
    queryFn: () => get(api.GET("/api/v1/articles", { params: { query: { q } } })),
    enabled: enabled && !!hasArticles,
  });
  return {
    ready: enabled,
    busy: enabled && (tickets.isFetching || people.isFetching || articles.isFetching),
    failed: tickets.isError || people.isError || articles.isError,
    tickets: enabled ? (tickets.data?.items ?? []) : [],
    people: enabled ? (people.data?.items ?? []) : [],
    articles: enabled ? (articles.data ?? []).slice(0, 5) : [],
  };
}

/** Ctrl+K: find a ticket, a person or an article. */
export function SearchBox() {
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [text, setText] = useState("");
  const found = useSearch(open ? text : "");

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key.toLowerCase() !== "k" || !(e.metaKey || e.ctrlKey)) return;
      e.preventDefault();
      setOpen((o) => !o);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  const go = (href: string) => {
    setOpen(false);
    setText("");
    router.push(href);
  };
  const nothing = found.ready && !found.busy && !found.tickets.length && !found.people.length && !found.articles.length;

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label="Search"
        className="flex h-9 items-center gap-2 rounded-full border border-border bg-card px-3 text-[13px] text-muted-foreground transition-colors outline-none hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/40 max-sm:w-9 max-sm:justify-center max-sm:px-0 sm:w-64"
      >
        <IconSearch className="size-4 shrink-0" aria-hidden />
        <span className="max-sm:hidden">Search tickets, people, articles</span>
      </button>
      <CommandDialog open={open} onOpenChange={setOpen} title="Search" description="Find a ticket, a person or an article." className="top-[20%] translate-y-0">
        {/* The server does the matching, so the list must not filter again. */}
        <Command shouldFilter={false}>
          <CommandInput value={text} onValueChange={setText} placeholder="Type a ticket number, name or word" />
          <CommandList className="max-h-[60vh]">
            {(!found.ready || nothing || found.failed) && (
              <p role="status" className="px-4 py-8 text-center text-[13px] text-muted-foreground">
                {!found.ready ? "Type at least two letters." : found.failed ? "Search isn't working right now. Try again." : "Nothing found. Try another word."}
              </p>
            )}
            {found.tickets.length > 0 && (
              <CommandGroup heading="Tickets">
                {found.tickets.map((t) => (
                  <CommandItem key={t.id} value={`ticket-${t.id}`} onSelect={() => go(`/tickets/${t.id}`)}>
                    <span className="w-12 shrink-0 text-muted-foreground tabular-nums">{t.number}</span>
                    <span className="min-w-0 flex-1 truncate">{t.subject}</span>
                    <StatusBadge status={t.status} />
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {found.people.length > 0 && (
              <CommandGroup heading="People">
                {found.people.map((p) => (
                  <CommandItem key={p.id} value={`person-${p.id}`} onSelect={() => go(`/customers?q=${encodeURIComponent(p.email)}`)}>
                    <IconUser aria-hidden />
                    <span className="truncate">{p.name}</span>
                    <span className="ml-auto truncate text-xs text-muted-foreground">{p.company ?? p.email}</span>
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
            {found.articles.length > 0 && (
              <CommandGroup heading="Articles">
                {found.articles.map((a) => (
                  <CommandItem key={a.id} value={`article-${a.id}`} onSelect={() => go(`/knowledge-base/${a.id}`)}>
                    <IconArticle aria-hidden />
                    <span className="truncate">{a.title}</span>
                    <span className="ml-auto text-xs text-muted-foreground">{a.topic}</span>
                  </CommandItem>
                ))}
              </CommandGroup>
            )}
          </CommandList>
        </Command>
      </CommandDialog>
    </>
  );
}
