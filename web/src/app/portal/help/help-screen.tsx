"use client";

import { useState } from "react";
import Link from "next/link";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { SearchField } from "@/components/app/search-field";
import { api, get } from "@/lib/api";
import { keys } from "@/lib/queries";

export function HelpScreen() {
  const [q, setQ] = useState("");
  const articles = useQuery({
    queryKey: [...keys.portal, "help", q],
    queryFn: () => get(api.GET("/api/v1/portal/help", { params: { query: { q: q || undefined } } })),
    placeholderData: keepPreviousData,
  });
  const topics = Map.groupBy(articles.data ?? [], (a) => a.topic);
  return (
    <Page className="max-w-5xl gap-8">
      <div className="mx-auto grid w-full max-w-xl gap-5 pt-8 text-center">
        <h1 className="text-3xl font-medium tracking-tight">How can we help?</h1>
        <SearchField label="Search help articles" value={q} onChange={setQ} className="h-12 flex-none border border-border bg-card text-left" />
      </div>
      {articles.isError ? <LoadError error={articles.error} retry={() => articles.refetch()} /> : articles.isPending ? <Loading /> : articles.data.length === 0 ? (
        <p className="text-center text-muted-foreground">{q ? "Nothing found." : "No articles yet."} <Link href="/portal/tickets/new" className="text-primary underline underline-offset-4">Ask us instead</Link>.</p>
      ) : (
        [...topics].map(([topic, items]) => (
          <section key={topic} aria-label={topic} className="grid gap-3">
            <h2 className="text-[15px] font-medium">{topic}</h2>
            <ul className="grid gap-3 sm:grid-cols-2">
              {items.map((a) => (
                <li key={a.id}>
                  <Link href={`/portal/help/${a.slug}`} className="block h-full rounded-2xl border border-border bg-card p-4 outline-none transition-colors hover:border-primary/40 focus-visible:ring-2 focus-visible:ring-ring">
                    <span className="block font-medium">{a.title}</span>
                    <span className="mt-0.5 block text-[13px] text-muted-foreground">{a.summary}</span>
                  </Link>
                </li>
              ))}
            </ul>
          </section>
        ))
      )}
    </Page>
  );
}
