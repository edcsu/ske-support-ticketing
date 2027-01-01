"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Page } from "@/components/app/bits";
import { PageHeader } from "@/components/overtrue/page-header";
import { useMe } from "@/lib/queries";
import { cn } from "@/lib/utils";
import { AuditSection } from "./audit";
import { FlagsSection } from "./flags";
import { CategoriesSection, SavedRepliesSection, SlaSection, TagsSection, TeamsSection } from "./lists";
import { MessagesSection } from "./messages";
import { PeopleSection } from "./people";

const sections = [
  { id: "people", label: "People", Section: PeopleSection },
  { id: "teams", label: "Teams", Section: TeamsSection },
  { id: "categories", label: "Categories", Section: CategoriesSection },
  { id: "sla", label: "SLA targets", Section: SlaSection },
  { id: "tags", label: "Tags", Section: TagsSection },
  { id: "replies", label: "Saved replies", Section: SavedRepliesSection },
  { id: "flags", label: "Feature flags", Section: FlagsSection },
  { id: "messages", label: "Stuck messages", Section: MessagesSection },
  { id: "audit", label: "Audit log", Section: AuditSection },
];

export function AdminScreen() {
  const { data: me } = useMe();
  const wanted = useSearchParams().get("section");
  const { id, Section } = sections.find((s) => s.id === wanted) ?? sections[0];

  // The API checks this too. Here it just avoids a page full of errors.
  if (me?.role !== "Admin") return <Page className="max-w-xl pt-16"><p className="text-center text-muted-foreground">Only admins can open this page.</p></Page>;
  return (
    <Page>
      <PageHeader title="Admin" description="People, lists and switches for the whole desk." />
      <div className="grid grid-cols-[minmax(0,1fr)] items-start gap-4 lg:grid-cols-[200px_minmax(0,1fr)]">
        <nav aria-label="Admin sections" className="flex gap-1 overflow-x-auto lg:sticky lg:top-20 lg:flex-col">
          {sections.map((s) => (
            <Link key={s.id} href={`/admin?section=${s.id}`} aria-current={s.id === id ? "page" : undefined}
              className={cn("shrink-0 rounded-xl px-3 py-2 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring", s.id === id && "bg-card font-medium text-foreground ring-1 ring-border")}>
              {s.label}
            </Link>
          ))}
        </nav>
        <Section />
      </div>
    </Page>
  );
}
