"use client";

import { useState } from "react";
import Link from "next/link";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconBolt, IconDots, IconPlus } from "@tabler/icons-react";
import { FormError, LoadError, Loading, Page } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/components/glint/sheet";
import { useToast } from "@/components/glint/toast";
import { EmptyState } from "@/components/overtrue/empty-state";
import { Timeline, TimelineConnector, TimelineContent, TimelineDescription, TimelineHeader, TimelineItem, TimelineMarker, TimelineRail, TimelineTime, TimelineTitle } from "@/components/overtrue/event-timeline";
import { PageHeader } from "@/components/overtrue/page-header";
import { Switch } from "@/components/ui/switch";
import { useNames } from "@/hooks/use-names";
import { api, errorText, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys, useFeature } from "@/lib/queries";
import type { RuleInfo } from "@/lib/types";
import { RuleEditor } from "./rule-editor";
import { actionTexts, conditionText, triggerLabels } from "./rule-text";

function Runs({ rule }: { rule: RuleInfo }) {
  const runs = useQuery({
    queryKey: [...keys.rules, rule.id, "runs"],
    queryFn: () => get(api.GET("/api/v1/rules/{id}/runs", { params: { path: { id: rule.id } } })),
  });
  if (runs.isError) return <LoadError error={runs.error} retry={() => runs.refetch()} />;
  if (runs.isPending) return <Loading />;
  if (!runs.data.length) return <p className="text-muted-foreground">It hasn&apos;t run yet.</p>;
  return (
    <Timeline>
      {runs.data.map((run) => (
        <TimelineItem key={run.id}>
          <TimelineRail><TimelineMarker><IconBolt aria-hidden /></TimelineMarker><TimelineConnector /></TimelineRail>
          <TimelineContent>
            <TimelineHeader>
              <TimelineTitle><Link href={`/tickets/${run.ticketId}`} className="hover:underline">Ticket {run.ticketNumber}</Link></TimelineTitle>
              <TimelineTime dateTime={run.ranAtUtc}>{formatDateTime(run.ranAtUtc)}</TimelineTime>
            </TimelineHeader>
            <TimelineDescription>{run.summary}</TimelineDescription>
          </TimelineContent>
        </TimelineItem>
      ))}
    </Timeline>
  );
}

export function AutomationScreen() {
  const client = useQueryClient();
  const { toast } = useToast();
  const nameOf = useNames();
  const isOn = useFeature("automation");
  const rules = useQuery({ queryKey: keys.rules, queryFn: () => get(api.GET("/api/v1/rules")), enabled: isOn === true });
  const [editing, setEditing] = useState<RuleInfo | "new" | null>(null);
  const [history, setHistory] = useState<RuleInfo | null>(null);
  const [deleting, setDeleting] = useState<RuleInfo | null>(null);
  const refresh = () => client.invalidateQueries({ queryKey: keys.rules });

  const toggle = useMutation({
    mutationFn: ({ rule, on }: { rule: RuleInfo; on: boolean }) =>
      get(api.PUT("/api/v1/rules/{id}", {
        params: { path: { id: rule.id } },
        body: { id: rule.id, name: rule.name, trigger: rule.trigger, conditions: rule.conditions, actions: rule.actions, position: rule.position, isEnabled: on },
      })),
    onError: (error) => toast({ title: "Couldn't change the rule", description: errorText(error), variant: "error" }),
    onSettled: refresh,
  });
  const remove = useMutation({
    mutationFn: (id: string) => get(api.DELETE("/api/v1/rules/{id}", { params: { path: { id } } })),
    onSuccess: () => { setDeleting(null); refresh(); },
  });

  if (isOn === false) {
    return (
      <Page className="max-w-5xl">
        <PageHeader title="Automation" />
        <EmptyState icon={<IconBolt />} title="Automation is switched off" description="An admin can switch it on under Admin, Feature flags." />
      </Page>
    );
  }

  if (editing) {
    const nextPosition = Math.max(0, ...(rules.data ?? []).map((r) => r.position)) + 1;
    return <Page className="max-w-4xl"><h1 className="sr-only">Automation</h1><RuleEditor rule={editing === "new" ? null : editing} nextPosition={nextPosition} onDone={() => setEditing(null)} /></Page>;
  }

  return (
    <Page className="max-w-5xl">
      <PageHeader title="Automation" description="Rules that do the routine work. They never close tickets, and they don't set each other off."
        actions={<Button startIcon={<IconPlus />} onClick={() => setEditing("new")}>New rule</Button>} />
      {rules.isError ? <LoadError error={rules.error} retry={() => rules.refetch()} /> : rules.isPending ? <Loading /> : rules.data.length === 0 ? (
        <EmptyState icon={<IconBolt />} title="No rules yet" description="Try one that sends urgent tickets to the right team." action={<Button variant="outline" onClick={() => setEditing("new")}>New rule</Button>} />
      ) : (
        <ul className="grid gap-3">
          {rules.data.map((rule) => (
            <li key={rule.id} className="flex items-start gap-4 rounded-2xl border border-border bg-card p-4 sm:p-5">
              <Switch className="mt-0.5" checked={toggle.isPending && toggle.variables.rule.id === rule.id ? toggle.variables.on : rule.isEnabled} disabled={toggle.isPending} aria-label={`${rule.name} is on`} onCheckedChange={(on) => toggle.mutate({ rule, on })} />
              <div className="min-w-0 flex-1">
                <h2 className="font-medium">{rule.name}</h2>
                <p className="mt-1 text-[13px] leading-5 text-muted-foreground [overflow-wrap:anywhere]">
                  {triggerLabels[rule.trigger]}{rule.conditions.length > 0 && `, and ${rule.conditions.map((c) => conditionText(c, nameOf)).join(", and ")}`}: <span className="text-foreground">{actionTexts(rule.actions, nameOf).join(", ")}</span>.
                </p>
                <button type="button" onClick={() => setHistory(rule)} className="mt-2 rounded text-xs text-muted-foreground outline-none hover:text-foreground hover:underline focus-visible:ring-2 focus-visible:ring-ring">
                  {rule.runs ? `Ran ${rule.runs} ${rule.runs === 1 ? "time" : "times"}, last on ${formatDateTime(rule.lastRunAtUtc!)}` : "Hasn't run yet"}
                </button>
              </div>
              <DropdownMenu>
                <DropdownMenuTrigger aria-label={`Actions for ${rule.name}`} className="size-8 rounded-full border-0 bg-transparent p-0 shadow-none"><IconDots aria-hidden /></DropdownMenuTrigger>
                <DropdownMenuContent align="end">
                  <DropdownMenuItem onSelect={() => setEditing(rule)}>Edit</DropdownMenuItem>
                  <DropdownMenuItem onSelect={() => setHistory(rule)}>See what it did</DropdownMenuItem>
                  <DropdownMenuItem variant="destructive" onSelect={() => { remove.reset(); setDeleting(rule); }}>Delete</DropdownMenuItem>
                </DropdownMenuContent>
              </DropdownMenu>
            </li>
          ))}
        </ul>
      )}
      <Sheet open={!!history} onOpenChange={(open) => !open && setHistory(null)}>
        <SheetContent>
          <SheetHeader><SheetTitle>{history?.name}</SheetTitle><SheetDescription>What this rule did lately.</SheetDescription></SheetHeader>
          <div className="mt-5">{history && <Runs rule={history} />}</div>
        </SheetContent>
      </Sheet>
      <Dialog open={!!deleting} onOpenChange={(open) => !open && setDeleting(null)}>
        <DialogContent>
          <DialogHeader><DialogTitle>Delete this rule?</DialogTitle><DialogDescription>{deleting?.name} and its history will be gone. To stop it for now, switch it off instead.</DialogDescription></DialogHeader>
          <FormError>{remove.isError && errorText(remove.error)}</FormError>
          <DialogFooter>
            <Button variant="outline" onClick={() => setDeleting(null)}>Keep it</Button>
            <Button variant="destructive" loading={remove.isPending} onClick={() => deleting && remove.mutate(deleting.id)}>Delete</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </Page>
  );
}
