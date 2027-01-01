"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconDots, IconPlus, IconUsers } from "@tabler/icons-react";
import { Field, FormError, LoadError, Loading, Page } from "@/components/app/bits";
import { SearchField } from "@/components/app/search-field";
import { SetupLinkDialog } from "@/components/app/setup-link";
import { Badge } from "@/components/glint/badge";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { Input } from "@/components/glint/input";
import { Pagination } from "@/components/glint/pagination";
import { Select } from "@/components/glint/select";
import { Sheet, SheetContent, SheetDescription, SheetFooter, SheetHeader, SheetTitle } from "@/components/glint/sheet";
import { Table, type TableColumn } from "@/components/glint/table";
import { useToast } from "@/components/glint/toast";
import { EmptyState } from "@/components/overtrue/empty-state";
import { PageHeader } from "@/components/overtrue/page-header";
import { Person } from "@/components/tickets/badges";
import { api, ApiError, errorText, get } from "@/lib/api";
import { keys, useFeature, useLookups, useMe } from "@/lib/queries";
import type { CustomerRow } from "@/lib/types";

const pageSize = 20;
const none = "none";
const isNew = "new";

/** Add or change a customer. Give it a key per customer, so each one starts fresh. */
function CustomerForm({ customer, canSetLead, onDone }: { customer: CustomerRow | null; canSetLead: boolean; onDone: () => void }) {
  const client = useQueryClient();
  const { data: lookups } = useLookups();
  const { toast } = useToast();
  const [form, setForm] = useState({
    name: customer?.name ?? "",
    email: customer?.email ?? "",
    phone: customer?.phone ?? "",
    companyId: customer?.companyId ?? none,
    newCompany: "",
    isCompanyLead: customer?.isCompanyLead ?? false,
  });
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));

  const save = useMutation({
    mutationFn: async () => {
      let companyId = form.companyId === none ? null : form.companyId;
      if (companyId === isNew) {
        const company = await get(api.POST("/api/v1/customers/companies", { body: { name: form.newCompany.trim() } }));
        companyId = company.id;
        // If the next step fails, don't add the company a second time.
        await client.invalidateQueries({ queryKey: keys.lookups });
        set({ companyId, newCompany: "" });
      }
      const body = { id: customer?.id ?? null, name: form.name.trim(), email: form.email.trim(), phone: form.phone.trim() || null, companyId, isCompanyLead: !!companyId && form.isCompanyLead };
      return customer
        ? get(api.PUT("/api/v1/customers/{id}", { params: { path: { id: customer.id } }, body }))
        : get(api.POST("/api/v1/customers", { body }));
    },
    onSuccess: () => {
      toast({ title: customer ? "Customer saved" : "Customer added", variant: "success" });
      client.invalidateQueries({ queryKey: keys.customers });
      onDone();
    },
  });
  const fieldError = (name: string) => (save.error instanceof ApiError ? save.error.fields[name]?.[0] : undefined);

  return (
    <form className="grid gap-5" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
      <SheetHeader>
        <SheetTitle>{customer ? "Edit customer" : "Add a customer"}</SheetTitle>
        <SheetDescription>{customer ? customer.email : "You can give them portal access after you add them."}</SheetDescription>
      </SheetHeader>
      <FormError>{save.isError && errorText(save.error)}</FormError>
      <Field label="Name" required>{(id) => <Input id={id} value={form.name} onChange={(e) => set({ name: e.target.value })} error={fieldError("name")} maxLength={120} required />}</Field>
      <Field label="Email" required>{(id) => <Input id={id} type="email" value={form.email} onChange={(e) => set({ email: e.target.value })} error={fieldError("email")} required />}</Field>
      <Field label="Phone" optional>{(id) => <Input id={id} type="tel" value={form.phone} onChange={(e) => set({ phone: e.target.value })} error={fieldError("phone")} />}</Field>
      <Field label="Company" optional>
        {(id) => (
          <Select id={id} className="max-w-none" value={form.companyId} onValueChange={(companyId) => set({ companyId })}
            options={[{ value: none, label: "No company" }, { value: isNew, label: "Add a new one" }, ...(lookups?.companies ?? []).map((c) => ({ value: c.id, label: c.name }))]} />
        )}
      </Field>
      {form.companyId === isNew && (
        <Field label="Company name" required>{(id) => <Input id={id} value={form.newCompany} onChange={(e) => set({ newCompany: e.target.value })} maxLength={120} required />}</Field>
      )}
      <Checkbox
        label="Company lead"
        description={canSetLead ? "Sees every ticket from their company in the portal, not just their own." : "Only a manager can change this."}
        checked={form.isCompanyLead && form.companyId !== none}
        disabled={!canSetLead || form.companyId === none}
        onChange={(e) => set({ isCompanyLead: e.target.checked })}
      />
      <SheetFooter>
        <Button variant="outline" onClick={onDone}>Cancel</Button>
        <Button type="submit" loading={save.isPending}>Save</Button>
      </SheetFooter>
    </form>
  );
}

export function CustomersScreen() {
  const router = useRouter();
  const params = useSearchParams();
  const client = useQueryClient();
  const { toast } = useToast();
  const { data: me } = useMe();
  const hasPortal = useFeature("portal");
  const isManager = me?.role === "Manager" || me?.role === "Admin";
  const [editing, setEditing] = useState<{ customer: CustomerRow | null } | null>(null);
  const [link, setLink] = useState<{ name: string; url: string } | null>(null);

  const q = params.get("q") ?? "";
  const page = Math.max(1, Number(params.get("page")) || 1);
  const customers = useQuery({
    queryKey: [...keys.customers, "list", q, page],
    queryFn: () => get(api.GET("/api/v1/customers", { params: { query: { Q: q || undefined, Page: page, PageSize: pageSize } } })),
    placeholderData: keepPreviousData,
  });
  const go = (nextQ: string, nextPage: number) => {
    const next = new URLSearchParams();
    if (nextQ) next.set("q", nextQ);
    if (nextPage > 1) next.set("page", String(nextPage));
    router.push(`/customers?${next}`, { scroll: false });
  };

  const access = useMutation({
    mutationFn: async ({ customer, on }: { customer: CustomerRow; on: boolean }) => {
      const path = { params: { path: { id: customer.id } } };
      if (on) return { name: customer.name, link: await get(api.POST("/api/v1/customers/{id}/portal-access", path)) };
      await get(api.DELETE("/api/v1/customers/{id}/portal-access", path));
      return { name: customer.name, link: null };
    },
    onSuccess: ({ name, link }) => {
      if (link) setLink({ name, url: link.url });
      else toast({ title: `${name} can't sign in to the portal any more`, variant: "success" });
    },
    onError: (error) => toast({ title: "Couldn't change portal access", description: errorText(error), variant: "error" }),
    onSettled: () => client.invalidateQueries({ queryKey: keys.customers }),
  });

  const columns: TableColumn<CustomerRow>[] = [
    { key: "name", header: "Name", cell: (c) => <span className="flex items-center gap-2"><Person name={c.name} detail={c.email} className="max-w-72" />{c.isCompanyLead && <Badge size="sm" variant="outline">Lead</Badge>}</span> },
    { key: "company", header: "Company", cell: (c) => c.company ?? <span className="text-muted-foreground">None</span> },
    { key: "phone", header: "Phone", cell: (c) => <span className="text-muted-foreground tabular-nums">{c.phone ?? "–"}</span> },
    { key: "tickets", header: "Tickets", align: "right", cell: (c) => <Link href={`/tickets?tab=All&customer=${c.id}`} className="tabular-nums hover:text-primary hover:underline" aria-label={`${c.tickets} tickets from ${c.name}`}>{c.tickets}</Link> },
    { key: "portal", header: "Portal", cell: (c) => c.portal === "Active" ? <Badge size="sm" variant="success" dot>On</Badge> : <span className="text-muted-foreground">{c.portal === "Off" ? "Switched off" : "Not set up"}</span> },
    {
      key: "actions", header: <span className="sr-only">Actions</span>, align: "right", cell: (c) => (
        <DropdownMenu>
          <DropdownMenuTrigger aria-label={`Actions for ${c.name}`} className="size-8 rounded-full border-0 bg-transparent p-0 shadow-none"><IconDots aria-hidden /></DropdownMenuTrigger>
          <DropdownMenuContent align="end">
            <DropdownMenuItem onSelect={() => setEditing({ customer: c })}>Edit</DropdownMenuItem>
            {isManager && hasPortal && <DropdownMenuItem onSelect={() => access.mutate({ customer: c, on: true })}>{c.portal === "None" ? "Give portal access" : "New set-up link"}</DropdownMenuItem>}
            {isManager && hasPortal && c.portal === "Active" && <DropdownMenuItem variant="destructive" onSelect={() => access.mutate({ customer: c, on: false })}>Turn off portal access</DropdownMenuItem>}
          </DropdownMenuContent>
        </DropdownMenu>
      ),
    },
  ];
  const total = customers.data?.total ?? 0;

  return (
    <Page>
      <PageHeader title="Customers" description="The people and companies you help." actions={<Button startIcon={<IconPlus />} onClick={() => setEditing({ customer: null })}>Add customer</Button>} />
      <section className="grid min-w-0 grid-cols-[minmax(0,1fr)] gap-3 rounded-3xl border border-border bg-card p-3">
        <SearchField label="Search customers" placeholder="Name, email or company" value={q} onChange={(text) => go(text, 1)} className="max-w-sm" />
        {customers.isError ? <LoadError error={customers.error} retry={() => customers.refetch()} /> : customers.isPending ? <Loading rows={8} /> : (
          <Table columns={columns} rows={customers.data.items} selectable={false} stickyHeader={false}
            empty={<EmptyState icon={<IconUsers />} title={q ? "Nobody found" : "No customers yet"} description={q ? "Try another name or email." : "Add the first one to log a ticket for them."} />} />
        )}
        {total > pageSize && (
          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border px-2 pt-3">
            <p className="text-[13px] text-muted-foreground tabular-nums">{total} customers</p>
            <Pagination total={Math.ceil(total / pageSize)} page={page} onPageChange={(p) => go(q, p)} />
          </div>
        )}
      </section>
      <Sheet open={!!editing} onOpenChange={(open) => !open && setEditing(null)}>
        <SheetContent>
          {editing && <CustomerForm key={editing.customer?.id ?? isNew} customer={editing.customer} canSetLead={isManager} onDone={() => setEditing(null)} />}
        </SheetContent>
      </Sheet>
      <SetupLinkDialog name={link?.name ?? ""} url={link?.url ?? null} onClose={() => setLink(null)} />
    </Page>
  );
}
