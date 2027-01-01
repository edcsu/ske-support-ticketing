"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconBook2 } from "@tabler/icons-react";
import { Field, FormError, Page, Panel, Textarea } from "@/components/app/bits";
import { fileTypes, maxFileSize, uploadFile } from "@/components/app/upload";
import { Button, buttonVariants } from "@/components/glint/button";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { useToast } from "@/components/glint/toast";
import { FileUpload, type FileUploadItem } from "@/components/overtrue/file-upload";
import { PageHeader } from "@/components/overtrue/page-header";
import { api, ApiError, errorText, get } from "@/lib/api";
import { keys, useFeature } from "@/lib/queries";

/** Articles that may answer the question before it's sent. */
function Suggestions({ subject }: { subject: string }) {
  const [q, setQ] = useState("");
  useEffect(() => {
    const timer = setTimeout(() => setQ(subject.trim()), 500);
    return () => clearTimeout(timer);
  }, [subject]);
  const { data = [] } = useQuery({
    queryKey: [...keys.portal, "suggest", q],
    queryFn: () => get(api.GET("/api/v1/portal/help/suggest", { params: { query: { q } } })),
    enabled: q.length > 3,
  });
  if (q.length <= 3 || !data.length) return null;
  return (
    <aside aria-label="Articles that may help" className="rounded-xl bg-primary/[0.06] p-4">
      <h2 className="mb-2 text-[13px] font-medium">This may already answer it</h2>
      <ul className="grid gap-2">
        {data.map((a) => (
          <li key={a.id}>
            {/* A new tab, so the half-written ticket stays put. */}
            <a href={`/portal/help/${a.slug}`} target="_blank" rel="noopener" className="flex items-start gap-2 rounded text-[13px] outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring">
              <IconBook2 className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden />
              <span><span className="font-medium">{a.title}</span> <span className="text-muted-foreground">{a.summary}</span><span className="sr-only"> (opens in a new tab)</span></span>
            </a>
          </li>
        ))}
      </ul>
    </aside>
  );
}

export function NewPortalTicket() {
  const router = useRouter();
  const client = useQueryClient();
  const { toast } = useToast();
  const hasArticles = useFeature("knowledge-base");
  const { data: categories = [] } = useQuery({ queryKey: [...keys.portal, "categories"], queryFn: () => get(api.GET("/api/v1/portal/categories")), staleTime: 60_000 });
  const [form, setForm] = useState({ subject: "", description: "", categoryId: "" });
  const [files, setFiles] = useState<FileUploadItem[]>([]);
  const [missing, setMissing] = useState(false);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));

  const send = useMutation({
    mutationFn: async () => {
      const made = await get(api.POST("/api/v1/portal/tickets", { body: form }));
      const sent = await Promise.allSettled(files.filter((f) => f.file).map((f) => uploadFile(made.id, f.file!, false)));
      return { made, failed: sent.filter((r) => r.status === "rejected").length };
    },
    onSuccess: ({ made, failed }) => {
      toast(failed
        ? { title: `Ticket ${made.number} sent`, description: `${failed} ${failed === 1 ? "file" : "files"} didn't upload. Try again on the ticket.`, variant: "warning", duration: 8000 }
        : { title: `Ticket ${made.number} sent`, description: "We'll get back to you here.", variant: "success" });
      client.invalidateQueries({ queryKey: keys.portal });
      router.push(`/portal/tickets/${made.id}`);
    },
  });
  const problem = (field: string) => (send.error instanceof ApiError ? send.error.fields[field]?.[0] : undefined);

  return (
    <Page className="max-w-3xl">
      <PageHeader title="New ticket" description="Tell us what's wrong and we'll take it from there." />
      <Panel>
        <form className="grid grid-cols-[minmax(0,1fr)] gap-5" onSubmit={(e) => {
          e.preventDefault();
          setMissing(!form.categoryId);
          if (form.categoryId) send.mutate();
        }}>
          <FormError>{send.isError && errorText(send.error)}</FormError>
          <Field label="Subject" required>{(id) => <Input id={id} value={form.subject} onChange={(e) => set({ subject: e.target.value })} error={problem("subject")} placeholder="I was charged twice" maxLength={200} required />}</Field>
          {hasArticles && <Suggestions subject={form.subject} />}
          <Field label="Category" required error={missing && !form.categoryId ? "Pick a category." : problem("categoryId")}>{(id) => (
            <Select id={id} className="max-w-none" value={form.categoryId} onValueChange={(categoryId) => set({ categoryId })} placeholder="Pick one" options={categories.map((c) => ({ value: c.id, label: c.name }))} />
          )}</Field>
          <Field label="What's going on?" required error={problem("description")}>{(id) => <Textarea id={id} className="min-h-40" value={form.description} onChange={(e) => set({ description: e.target.value })} maxLength={20_000} required />}</Field>
          <Field label="Files" optional>{() => <FileUpload files={files} onFilesChange={setFiles} accept={fileTypes} maxSize={maxFileSize} maxFiles={10} locale="en-GB" hint="PDF, images, Office, text, CSV or ZIP, up to 10 MB each" />}</Field>
          <div className="flex justify-end gap-2">
            <Link href="/portal" className={buttonVariants({ variant: "outline" })}>Cancel</Link>
            <Button type="submit" loading={send.isPending}>Send</Button>
          </div>
        </form>
      </Panel>
    </Page>
  );
}
