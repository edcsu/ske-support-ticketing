"use client";

import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { IconArrowLeft } from "@tabler/icons-react";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { MarkdownText } from "@/components/app/markdown";
import { api, get } from "@/lib/api";
import { formatDay } from "@/lib/format";
import { keys } from "@/lib/queries";

export function HelpArticle({ slug }: { slug: string }) {
  const article = useQuery({
    queryKey: [...keys.portal, "article", slug],
    queryFn: () => get(api.GET("/api/v1/portal/help/{slug}", { params: { path: { slug } } })),
  });
  return (
    <Page className="max-w-3xl">
      <Link href="/portal/help" className="flex items-center gap-1.5 justify-self-start text-[13px] text-muted-foreground hover:text-foreground"><IconArrowLeft className="size-4" aria-hidden /> All articles</Link>
      {article.isError ? <LoadError error={article.error} retry={() => article.refetch()} /> : article.isPending ? <Loading /> : (
        <article className="rounded-3xl border border-border bg-card p-6 sm:p-10">
          <h1 className="text-2xl font-medium tracking-tight">{article.data.title}</h1>
          <p className="mt-1 mb-6 text-[13px] text-muted-foreground">{article.data.topic} · Updated {formatDay(article.data.updatedAtUtc)}</p>
          <MarkdownText>{article.data.body}</MarkdownText>
          <p className="mt-8 border-t border-border pt-5 text-[13px] text-muted-foreground">Didn&apos;t help? <Link href="/portal/tickets/new" className="text-primary underline underline-offset-4">Send us a ticket</Link>.</p>
        </article>
      )}
    </Page>
  );
}
