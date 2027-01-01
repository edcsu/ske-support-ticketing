"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { IconChevronRight, IconPlus, IconTicket } from "@tabler/icons-react";
import { LoadError, Loading, Page } from "@/components/app/bits";
import { SearchField } from "@/components/app/search-field";
import { buttonVariants } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Pagination } from "@/components/glint/pagination";
import { EmptyState } from "@/components/overtrue/empty-state";
import { PageHeader } from "@/components/overtrue/page-header";
import { StatusBadge } from "@/components/tickets/badges";
import { api, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys } from "@/lib/queries";
import { cn } from "@/lib/utils";

export function PortalTickets() {
  const router = useRouter();
  const params = useSearchParams();
  const { data: profile } = useQuery({ queryKey: [...keys.portal, "me"], queryFn: () => get(api.GET("/api/v1/portal/me")) });
  const isLead = !!profile?.isCompanyLead;
  const wholeCompany = isLead && params.get("view") === "company";
  const openOnly = params.get("open") === "1";
  const q = params.get("q") ?? "";
  const page = Math.max(1, Number(params.get("page")) || 1);
  const tickets = useQuery({
    queryKey: [...keys.portal, "tickets", { wholeCompany, openOnly, q, page }],
    queryFn: () => get(api.GET("/api/v1/portal/tickets", { params: { query: { wholeCompany, openOnly, q: q || undefined, page } } })),
    placeholderData: keepPreviousData,
    refetchInterval: 60_000,
    enabled: !!profile,
  });
  const link = (change: Record<string, string | null>) => {
    const next = new URLSearchParams(params);
    next.delete("page");
    for (const [key, value] of Object.entries(change)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    return `/portal?${next}`;
  };

  return (
    <Page className="max-w-5xl">
      <PageHeader title={profile ? `Hi ${profile.name.split(" ")[0]}` : "Your tickets"} description="Everything you've asked us, and where it stands."
        actions={<Link href="/portal/tickets/new" className={buttonVariants()}><IconPlus aria-hidden /> New ticket</Link>} />
      <section aria-label="Tickets" className="grid grid-cols-[minmax(0,1fr)] gap-2 rounded-3xl border border-border bg-card p-3">
        <div className="flex flex-wrap items-center gap-3 pb-1">
          {isLead && (
            <nav aria-label="Whose tickets" className="flex rounded-full bg-muted p-1">
              {[{ label: "My tickets", view: null, on: !wholeCompany }, { label: "Whole company", view: "company", on: wholeCompany }].map((t) => (
                <Link key={t.label} href={link({ view: t.view })} aria-current={t.on ? "page" : undefined}
                  className={cn("rounded-full px-3.5 py-1 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring", t.on && "bg-card text-foreground shadow-sm")}>{t.label}</Link>
              ))}
            </nav>
          )}
          <SearchField label="Search tickets" value={q} onChange={(text) => router.push(link({ q: text }))} className="max-w-sm" />
          <Checkbox label="Still open" checked={openOnly} onChange={(e) => router.push(link({ open: e.target.checked ? "1" : null }))} />
        </div>
        {tickets.isError ? <LoadError error={tickets.error} retry={() => tickets.refetch()} /> : tickets.isPending ? <Loading /> : tickets.data.items.length === 0 ? (
          <EmptyState icon={<IconTicket />} title={q || openOnly ? "Nothing found" : "No tickets yet"} description={q || openOnly ? "Try fewer filters." : "Stuck on something? Tell us and we'll help."} />
        ) : (
          <ul className="divide-y divide-border">
            {tickets.data.items.map((t) => (
              <li key={t.id}>
                <Link href={`/portal/tickets/${t.id}`} className="flex items-center gap-3 rounded-xl px-3 py-3 outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring">
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-medium">{t.subject}</span>
                    <span className="block truncate text-xs text-muted-foreground">#{t.number} · {t.category}{wholeCompany && ` · ${t.raisedBy}`} · Updated {formatDateTime(t.updatedAtUtc)}</span>
                  </span>
                  <StatusBadge status={t.status} />
                  <IconChevronRight className="size-4 text-muted-foreground max-sm:hidden" aria-hidden />
                </Link>
              </li>
            ))}
          </ul>
        )}
        {tickets.data && tickets.data.total > tickets.data.pageSize && (
          <Pagination total={Math.ceil(tickets.data.total / tickets.data.pageSize)} page={page} onPageChange={(p) => router.push(link({ page: String(p) }))} />
        )}
      </section>
    </Page>
  );
}
