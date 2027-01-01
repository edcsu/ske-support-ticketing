"use client";

import { useState, type ReactNode } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { IconPlus, IconX } from "@tabler/icons-react";
import { Field, FormError, Loading, LoadError, Panel, Textarea } from "@/components/app/bits";
import { Badge } from "@/components/glint/badge";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { Input } from "@/components/glint/input";
import { useToast } from "@/components/glint/toast";
import { PriorityLabel } from "@/components/tickets/badges";
import { api, errorText, get } from "@/lib/api";
import { keys, useLookups, useTeams } from "@/lib/queries";
import { priorities, type SlaInfo } from "@/lib/types";

/** Saves something, refreshes the shared lists and closes the dialog. */
function useSave<T>(save: (value: T) => Promise<unknown>, onDone: () => void) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: save,
    onSuccess: () => {
      client.invalidateQueries({ queryKey: keys.lookups });
      client.invalidateQueries({ queryKey: keys.teams });
      onDone();
    },
  });
}

function Rows<T extends { id: string }>({ items, children, onEdit, name }: { items: T[]; children: (item: T) => ReactNode; onEdit: (item: T) => void; name: (item: T) => string }) {
  if (!items.length) return <p className="py-4 text-muted-foreground">Nothing here yet.</p>;
  return (
    <ul className="divide-y divide-border">
      {items.map((item) => (
        <li key={item.id} className="flex items-center gap-3 py-2.5">
          <div className="min-w-0 flex-1">{children(item)}</div>
          <Button variant="ghost" size="sm" aria-label={`Edit ${name(item)}`} onClick={() => onEdit(item)}>Edit</Button>
        </li>
      ))}
    </ul>
  );
}

const AddButton = ({ children, onClick }: { children: ReactNode; onClick: () => void }) => <Button size="sm" startIcon={<IconPlus />} onClick={onClick}>{children}</Button>;

type Named = { id: string | null; name: string };

export function TeamsSection() {
  const teams = useTeams();
  const [form, setForm] = useState<Named | null>(null);
  const save = useSave((t: Named) => (t.id
    ? get(api.PUT("/api/v1/admin/teams/{id}", { params: { path: { id: t.id } }, body: t }))
    : get(api.POST("/api/v1/admin/teams", { body: t }))), () => setForm(null));
  const open = (t: Named) => { save.reset(); setForm(t); };
  return (
    <Panel title="Teams" actions={<AddButton onClick={() => open({ id: null, name: "" })}>Add team</AddButton>}>
      {teams.isError ? <LoadError error={teams.error} retry={() => teams.refetch()} /> : teams.isPending ? <Loading /> : <Rows items={teams.data} name={(t) => t.name} onEdit={open}>{(t) => t.name}</Rows>}
      <Dialog open={!!form} onOpenChange={(o) => !o && setForm(null)}>
        <DialogContent>
          <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); if (form) save.mutate({ ...form, name: form.name.trim() }); }}>
            <DialogHeader><DialogTitle>{form?.id ? "Edit team" : "Add a team"}</DialogTitle></DialogHeader>
            <FormError>{save.isError && errorText(save.error)}</FormError>
            <Field label="Name" required>{(id) => <Input id={id} value={form?.name ?? ""} onChange={(e) => setForm((f) => f && { ...f, name: e.target.value })} maxLength={80} required />}</Field>
            <DialogFooter><Button variant="outline" onClick={() => setForm(null)}>Cancel</Button><Button type="submit" loading={save.isPending}>Save</Button></DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </Panel>
  );
}

export function CategoriesSection() {
  const { data, error, isPending, refetch } = useLookups();
  const [form, setForm] = useState<(Named & { isActive: boolean }) | null>(null);
  const save = useSave((c: Named & { isActive: boolean }) => (c.id
    ? get(api.PUT("/api/v1/admin/categories/{id}", { params: { path: { id: c.id } }, body: c }))
    : get(api.POST("/api/v1/admin/categories", { body: c }))), () => setForm(null));
  const open = (c: Named & { isActive: boolean }) => { save.reset(); setForm(c); };
  return (
    <Panel title="Categories" actions={<AddButton onClick={() => open({ id: null, name: "", isActive: true })}>Add category</AddButton>}>
      {error ? <LoadError error={error} retry={() => refetch()} /> : isPending ? <Loading /> : (
        <Rows items={data.categories} name={(c) => c.name} onEdit={open}>{(c) => <span className="flex items-center gap-2">{c.name}{!c.isActive && <Badge size="sm" variant="secondary">Off</Badge>}</span>}</Rows>
      )}
      <Dialog open={!!form} onOpenChange={(o) => !o && setForm(null)}>
        <DialogContent>
          <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); if (form) save.mutate({ ...form, name: form.name.trim() }); }}>
            <DialogHeader><DialogTitle>{form?.id ? "Edit category" : "Add a category"}</DialogTitle></DialogHeader>
            <FormError>{save.isError && errorText(save.error)}</FormError>
            <Field label="Name" required>{(id) => <Input id={id} value={form?.name ?? ""} onChange={(e) => setForm((f) => f && { ...f, name: e.target.value })} maxLength={80} required />}</Field>
            <Checkbox label="Can be picked for new tickets" description="Old tickets keep it either way." checked={form?.isActive ?? true} onChange={(e) => setForm((f) => f && { ...f, isActive: e.target.checked })} />
            <DialogFooter><Button variant="outline" onClick={() => setForm(null)}>Cancel</Button><Button type="submit" loading={save.isPending}>Save</Button></DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </Panel>
  );
}

function SlaForm({ targets }: { targets: SlaInfo[] }) {
  const { toast } = useToast();
  const [hours, setHours] = useState(() => Object.fromEntries(targets.map((t) => [t.priority, String(t.targetMinutes / 60)])));
  const save = useSave(
    () => get(api.PUT("/api/v1/admin/sla", { body: { targets: priorities.map((priority) => ({ priority, targetMinutes: Math.round(Number(hours[priority]) * 60) })) } })),
    () => toast({ title: "Targets saved", variant: "success" }),
  );
  return (
    <form className="grid max-w-sm gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(undefined); }}>
      <p className="text-[13px] text-muted-foreground">How many hours you have to resolve a ticket. The clock runs day and night, and stops while a ticket is Pending. New targets count for new tickets, or when a ticket&apos;s priority changes.</p>
      <FormError>{save.isError && errorText(save.error)}</FormError>
      {priorities.map((p) => (
        <div key={p} className="flex items-center gap-4">
          <label htmlFor={`sla-${p}`} className="w-24"><PriorityLabel priority={p} /></label>
          <Input id={`sla-${p}`} type="number" min={0.25} max={1440} step={0.25} required endIcon="hours" value={hours[p] ?? ""} onChange={(e) => setHours((h) => ({ ...h, [p]: e.target.value }))} />
        </div>
      ))}
      <Button type="submit" className="justify-self-start" loading={save.isPending}>Save</Button>
    </form>
  );
}

export function SlaSection() {
  const { data, error, refetch } = useLookups();
  return <Panel title="SLA targets">{error ? <LoadError error={error} retry={() => refetch()} /> : data ? <SlaForm targets={data.sla} /> : <Loading rows={4} />}</Panel>;
}

export function TagsSection() {
  const { data, error, refetch } = useLookups();
  const { toast } = useToast();
  const [asking, setAsking] = useState<string | null>(null);
  const remove = useSave((name: string) => get(api.DELETE("/api/v1/admin/tags/{name}", { params: { path: { name } } })), () => { setAsking(null); toast({ title: "Tag removed", variant: "success" }); });
  return (
    <Panel title="Tags">
      <p className="mb-4 text-[13px] text-muted-foreground">New tags show up here when someone adds one to a ticket.</p>
      {error ? <LoadError error={error} retry={() => refetch()} /> : !data ? <Loading rows={2} /> : data.tags.length === 0 ? <p className="text-muted-foreground">No tags yet.</p> : (
        <ul className="flex flex-wrap gap-2">
          {data.tags.map((t) => (
            <li key={t} className="inline-flex h-8 items-center gap-1 rounded-full border border-border pr-1 pl-3 text-[13px]">
              {t}
              <button type="button" aria-label={`Remove ${t}`} onClick={() => { remove.reset(); setAsking(t); }} className="grid size-6 place-items-center rounded-full text-muted-foreground outline-none hover:bg-muted hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"><IconX className="size-3.5" aria-hidden /></button>
            </li>
          ))}
        </ul>
      )}
      <Dialog open={!!asking} onOpenChange={(o) => !o && setAsking(null)}>
        <DialogContent>
          <DialogHeader><DialogTitle>Remove the tag “{asking}”?</DialogTitle></DialogHeader>
          <p className="mt-2 text-muted-foreground">It won&apos;t be suggested any more. Tickets that already have it keep it.</p>
          <FormError>{remove.isError && errorText(remove.error)}</FormError>
          <DialogFooter><Button variant="outline" onClick={() => setAsking(null)}>Keep it</Button><Button variant="destructive" loading={remove.isPending} onClick={() => asking && remove.mutate(asking)}>Remove</Button></DialogFooter>
        </DialogContent>
      </Dialog>
    </Panel>
  );
}

type Reply = { id: string | null; title: string; body: string };

export function SavedRepliesSection() {
  const { data, error, isPending, refetch } = useLookups();
  const [form, setForm] = useState<Reply | null>(null);
  const close = () => setForm(null);
  const save = useSave((r: Reply) => (r.id
    ? get(api.PUT("/api/v1/admin/saved-replies/{id}", { params: { path: { id: r.id } }, body: r }))
    : get(api.POST("/api/v1/admin/saved-replies", { body: r }))), close);
  const remove = useSave((id: string) => get(api.DELETE("/api/v1/admin/saved-replies/{id}", { params: { path: { id } } })), close);
  const open = (r: Reply) => { save.reset(); remove.reset(); setForm(r); };
  const problem = save.error ?? remove.error;
  return (
    <Panel title="Saved replies" actions={<AddButton onClick={() => open({ id: null, title: "", body: "" })}>Add reply</AddButton>}>
      {error ? <LoadError error={error} retry={() => refetch()} /> : isPending ? <Loading /> : (
        <Rows items={data.savedReplies} name={(r) => r.title} onEdit={open}>
          {(r) => <><span className="block font-medium">{r.title}</span><span className="block truncate text-[13px] text-muted-foreground">{r.body}</span></>}
        </Rows>
      )}
      <Dialog open={!!form} onOpenChange={(o) => !o && close()}>
        <DialogContent className="max-w-xl">
          <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); if (form) save.mutate(form); }}>
            <DialogHeader><DialogTitle>{form?.id ? "Edit reply" : "Add a reply"}</DialogTitle></DialogHeader>
            <FormError>{problem && errorText(problem)}</FormError>
            <Field label="Title" required>{(id) => <Input id={id} value={form?.title ?? ""} onChange={(e) => setForm((f) => f && { ...f, title: e.target.value })} maxLength={100} required />}</Field>
            <Field label="Text" required hint="{customer}, {number} and {agent} are filled in for you.">{(id) => <Textarea id={id} className="min-h-44" value={form?.body ?? ""} onChange={(e) => setForm((f) => f && { ...f, body: e.target.value })} required />}</Field>
            <DialogFooter>
              {form?.id && <Button variant="ghost" className="mr-auto text-destructive" loading={remove.isPending} onClick={() => remove.mutate(form.id!)}>Delete</Button>}
              <Button variant="outline" onClick={close}>Cancel</Button>
              <Button type="submit" loading={save.isPending}>Save</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </Panel>
  );
}
