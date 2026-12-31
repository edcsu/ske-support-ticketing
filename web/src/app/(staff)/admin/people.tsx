"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { IconDots, IconPlus } from "@tabler/icons-react";
import { Field, FormError, LoadError, Loading, Panel } from "@/components/app/bits";
import { SetupLinkDialog } from "@/components/app/setup-link";
import { Badge } from "@/components/glint/badge";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { Table, type TableColumn } from "@/components/glint/table";
import { useToast } from "@/components/glint/toast";
import { Person } from "@/components/tickets/badges";
import { api, ApiError, errorText, get } from "@/lib/api";
import { keys, useStaff, useTeams } from "@/lib/queries";
import type { StaffMember, UserRole } from "@/lib/types";

const none = "none";
const roles = [
  { value: "Agent", label: "Agent", description: "Works on tickets" },
  { value: "Manager", label: "Manager", description: "Also reports, rules and portal access" },
  { value: "Admin", label: "Admin", description: "Everything" },
];

function PersonForm({ person, onDone }: { person: StaffMember | null; onDone: (link?: { name: string; url: string }) => void }) {
  const client = useQueryClient();
  const { data: teams = [] } = useTeams();
  const [form, setForm] = useState({
    name: person?.name ?? "", email: person?.email ?? "", role: person?.role ?? ("Agent" as UserRole), teamId: person?.teamId ?? none, isActive: person?.isActive ?? true,
  });
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const save = useMutation({
    mutationFn: () => {
      const body = { ...form, id: person?.id ?? null, name: form.name.trim(), email: form.email.trim(), teamId: form.teamId === none ? null : form.teamId };
      return person ? get(api.PUT("/api/v1/admin/staff/{id}", { params: { path: { id: person.id } }, body })) : get(api.POST("/api/v1/admin/staff", { body }));
    },
    onSuccess: (saved) => {
      client.invalidateQueries({ queryKey: keys.staff });
      onDone(saved.setupUrl ? { name: saved.member.name, url: saved.setupUrl } : undefined);
    },
  });
  const problem = (field: string) => (save.error instanceof ApiError ? save.error.fields[field]?.[0] : undefined);
  return (
    <form className="grid gap-4" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
      <DialogHeader>
        <DialogTitle>{person ? `Edit ${person.name}` : "Add someone"}</DialogTitle>
        <DialogDescription>{person ? "Changes work from their next click." : "You'll get a link for them to pick a password."}</DialogDescription>
      </DialogHeader>
      <FormError>{save.isError && errorText(save.error)}</FormError>
      <Field label="Name" required>{(id) => <Input id={id} value={form.name} onChange={(e) => set({ name: e.target.value })} error={problem("name")} maxLength={120} required />}</Field>
      <Field label="Email" required>{(id) => <Input id={id} type="email" value={form.email} onChange={(e) => set({ email: e.target.value })} error={problem("email")} required />}</Field>
      <Field label="Role">{(id) => <Select id={id} className="max-w-none" value={form.role} onValueChange={(role) => set({ role: role as UserRole })} options={roles} />}</Field>
      <Field label="Team" optional>{(id) => <Select id={id} className="max-w-none" value={form.teamId} onValueChange={(teamId) => set({ teamId })} options={[{ value: none, label: "No team" }, ...teams.map((t) => ({ value: t.id, label: t.name }))]} />}</Field>
      {person && <Checkbox label="Can sign in" description="Untick this when someone leaves. Their work stays." checked={form.isActive} onChange={(e) => set({ isActive: e.target.checked })} />}
      <DialogFooter>
        <Button variant="outline" onClick={() => onDone()}>Cancel</Button>
        <Button type="submit" loading={save.isPending}>Save</Button>
      </DialogFooter>
    </form>
  );
}

export function PeopleSection() {
  const { toast } = useToast();
  const staff = useStaff();
  const { data: teams = [] } = useTeams();
  const [editing, setEditing] = useState<{ person: StaffMember | null } | null>(null);
  const [link, setLink] = useState<{ name: string; url: string } | null>(null);
  const newLink = useMutation({
    mutationFn: (person: StaffMember) => get(api.POST("/api/v1/admin/staff/{id}/setup-link", { params: { path: { id: person.id } } })).then((l) => ({ name: person.name, url: l.url })),
    onSuccess: setLink,
    onError: (error) => toast({ title: "Couldn't make a link", description: errorText(error), variant: "error" }),
  });
  const columns: TableColumn<StaffMember>[] = [
    { key: "name", header: "Name", cell: (s) => <Person name={s.name} detail={s.email} /> },
    { key: "role", header: "Role" },
    { key: "team", header: "Team", cell: (s) => teams.find((t) => t.id === s.teamId)?.name ?? <span className="text-muted-foreground">None</span> },
    { key: "isActive", header: "Sign-in", cell: (s) => (s.isActive ? <Badge size="sm" variant="success" dot>On</Badge> : <Badge size="sm" variant="secondary">Off</Badge>) },
    {
      key: "actions", header: <span className="sr-only">Actions</span>, align: "right", cell: (s) => (
        <DropdownMenu>
          <DropdownMenuTrigger aria-label={`Actions for ${s.name}`} className="size-8 rounded-full border-0 bg-transparent p-0 shadow-none"><IconDots aria-hidden /></DropdownMenuTrigger>
          <DropdownMenuContent align="end">
            <DropdownMenuItem onSelect={() => setEditing({ person: s })}>Edit</DropdownMenuItem>
            {s.isActive && <DropdownMenuItem onSelect={() => newLink.mutate(s)}>New password link</DropdownMenuItem>}
          </DropdownMenuContent>
        </DropdownMenu>
      ),
    },
  ];
  return (
    <Panel title="People" actions={<Button size="sm" startIcon={<IconPlus />} onClick={() => setEditing({ person: null })}>Add someone</Button>}>
      {staff.isError ? <LoadError error={staff.error} retry={() => staff.refetch()} /> : staff.isPending ? <Loading /> : <Table columns={columns} rows={staff.data} selectable={false} stickyHeader={false} />}
      <Dialog open={!!editing} onOpenChange={(open) => !open && setEditing(null)}>
        <DialogContent>
          {editing && <PersonForm key={editing.person?.id ?? "new"} person={editing.person} onDone={(l) => { setEditing(null); if (l) setLink(l); }} />}
        </DialogContent>
      </Dialog>
      <SetupLinkDialog name={link?.name ?? ""} url={link?.url ?? null} onClose={() => setLink(null)} />
    </Panel>
  );
}
