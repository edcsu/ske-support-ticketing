"use client";

import { useState } from "react";
import Link from "next/link";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { IconBook2, IconPlus } from "@tabler/icons-react";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { SearchField } from "@/components/app/search-field";
import { Badge } from "@/components/glint/badge";
import { buttonVariants } from "@/components/glint/button";
import { Table, type TableColumn } from "@/components/glint/table";
import { EmptyState } from "@/components/overtrue/empty-state";
import { PageHeader } from "@/components/overtrue/page-header";
import { api, get } from "@/lib/api";
import { formatDay } from "@/lib/format";
import { keys } from "@/lib/queries";
import type { ArticleRow } from "@/lib/types";

const columns: TableColumn<ArticleRow>[] = [
  {
    key: "title", header: "Title", cell: (a) => (
      <Link href={`/knowledge-base/${a.id}`} className="block max-w-xl outline-none focus-visible:underline">
        <span className="block truncate font-medium group-hover/row:text-primary">{a.title}</span>
        <span className="block truncate text-xs text-muted-foreground">{a.summary}</span>
      </Link>
    ),
  },
  { key: "topic", header: "Topic" },
  { key: "audience", header: "Who can read it", cell: (a) => (a.audience === "Everyone" ? "Everyone" : "Staff only") },
  { key: "isPublished", header: "State", cell: (a) => (a.isPublished ? <Badge size="sm" variant="success" dot>Published</Badge> : <Badge size="sm" variant="secondary">Draft</Badge>) },
  { key: "updatedAtUtc", header: "Updated", cell: (a) => <span className="text-muted-foreground">{formatDay(a.updatedAtUtc)}</span> },
];

export function ArticlesScreen() {
  const [q, setQ] = useState("");
  const articles = useQuery({
    queryKey: [...keys.articles, "list", q],
    queryFn: () => get(api.GET("/api/v1/articles", { params: { query: { q: q || undefined } } })),
    placeholderData: keepPreviousData,
  });
  return (
    <Page>
      <PageHeader title="Knowledge base" description="Answers you can reuse. Customers see the ones you publish for everyone."
        actions={<Link href="/knowledge-base/new" className={buttonVariants()}><IconPlus aria-hidden /> New article</Link>} />
      <section className="grid min-w-0 grid-cols-[minmax(0,1fr)] gap-3 rounded-3xl border border-border bg-card p-3">
        <SearchField label="Search articles" value={q} onChange={setQ} className="max-w-sm" />
        {articles.isError ? <LoadError error={articles.error} retry={() => articles.refetch()} /> : articles.isPending ? <Loading /> : (
          <Table columns={columns} rows={articles.data} selectable={false} stickyHeader={false}
            empty={<EmptyState icon={<IconBook2 />} title={q ? "Nothing found" : "No articles yet"} description={q ? "Try another word." : "Write down an answer you give often."} />} />
        )}
      </section>
    </Page>
  );
}
