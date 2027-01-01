"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconChevronRight } from "@tabler/icons-react";
import { Field, FormError, LoadError, Loading, Page, Panel, Textarea } from "@/components/app/bits";
import { MarkdownText } from "@/components/app/markdown";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/glint/tabs";
import { useToast } from "@/components/glint/toast";
import { api, ApiError, errorText, get } from "@/lib/api";
import { keys, useMe } from "@/lib/queries";
import type { ArticleDetails } from "@/lib/types";

const empty = { title: "", summary: "", body: "", topic: "", audience: "Everyone" as ArticleDetails["audience"], isPublished: false };

export function ArticleEditor({ id }: { id: string | null }) {
  const article = useQuery({
    queryKey: [...keys.articles, "one", id],
    queryFn: () => get(api.GET("/api/v1/articles/{id}", { params: { path: { id: id! } } })),
    enabled: !!id,
    // Don't swap the text out while someone is typing.
    refetchOnWindowFocus: false,
  });
  if (article.isError) return <Page className="max-w-xl pt-16"><LoadError error={article.error} retry={() => article.refetch()} /></Page>;
  if (id && !article.data) return <Page><Loading rows={8} /></Page>;
  return <Editor key={id ?? "new"} id={id} start={article.data ?? empty} />;
}

function Editor({ id, start }: { id: string | null; start: typeof empty }) {
  const router = useRouter();
  const client = useQueryClient();
  const { toast } = useToast();
  const { data: me } = useMe();
  const [form, setForm] = useState({ title: start.title, summary: start.summary, body: start.body, topic: start.topic, audience: start.audience, isPublished: start.isPublished });
  const [asking, setAsking] = useState(false);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));

  const save = useMutation({
    mutationFn: () => {
      const body = { id, ...form };
      return id ? get(api.PUT("/api/v1/articles/{id}", { params: { path: { id } }, body })) : get(api.POST("/api/v1/articles", { body }));
    },
    onSuccess: (savedId) => {
      toast({ title: form.isPublished ? "Saved and published" : "Draft saved", variant: "success" });
      client.invalidateQueries({ queryKey: keys.articles });
      if (!id) router.replace(`/knowledge-base/${savedId}`);
    },
  });
  const remove = useMutation({
    mutationFn: () => get(api.DELETE("/api/v1/articles/{id}", { params: { path: { id: id! } } })),
    onSuccess: () => {
      client.removeQueries({ queryKey: [...keys.articles, "one", id] });
      client.invalidateQueries({ queryKey: [...keys.articles, "list"] });
      router.push("/knowledge-base");
    },
  });
  const problem = (field: string) => (save.error instanceof ApiError ? save.error.fields[field]?.[0] : undefined);

  return (
    <Page className="max-w-6xl">
      <nav aria-label="Breadcrumb" className="flex items-center gap-1.5 text-[13px] text-muted-foreground">
        <Link href="/knowledge-base" className="hover:text-foreground">Knowledge base</Link>
        <IconChevronRight className="size-3.5" aria-hidden />
        <span aria-current="page" className="truncate text-foreground">{id ? start.title : "New article"}</span>
      </nav>
      <form className="grid grid-cols-[minmax(0,1fr)] items-start gap-4 lg:grid-cols-[minmax(0,1fr)_300px]" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <Panel className="grid grid-cols-[minmax(0,1fr)] gap-5">
          <h1 className="sr-only">{id ? "Edit article" : "New article"}</h1>
          <FormError>{save.isError && errorText(save.error)}</FormError>
          <Field label="Title" required>{(f) => <Input id={f} value={form.title} onChange={(e) => set({ title: e.target.value })} error={problem("title")} maxLength={160} required />}</Field>
          <Field label="Summary" hint="One line, shown in search results.">{(f) => <Input id={f} value={form.summary} onChange={(e) => set({ summary: e.target.value })} error={problem("summary")} maxLength={300} />}</Field>
          <Tabs defaultValue="write">
            <TabsList><TabsTrigger value="write">Write</TabsTrigger><TabsTrigger value="preview">Preview</TabsTrigger></TabsList>
            <TabsContent value="write">
              <Textarea aria-label="Article text" value={form.body} onChange={(e) => set({ body: e.target.value })} aria-invalid={!!problem("body")} className="min-h-96 font-mono text-[13px]" required />
              <p className="mt-1.5 text-xs text-muted-foreground">Use markdown: ## for a heading, - for a list, **bold**, [text](link).</p>
            </TabsContent>
            <TabsContent value="preview" className="min-h-96 rounded-xl border border-border p-5">
              {form.body.trim() ? <MarkdownText>{form.body}</MarkdownText> : <p className="text-muted-foreground">Nothing to show yet.</p>}
            </TabsContent>
          </Tabs>
        </Panel>
        <Panel className="grid gap-5">
          <Field label="Topic" required>{(f) => <Input id={f} value={form.topic} onChange={(e) => set({ topic: e.target.value })} error={problem("topic")} placeholder="Billing" maxLength={60} required />}</Field>
          <Field label="Who can read it">{(f) => (
            <Select id={f} className="max-w-none" value={form.audience} onValueChange={(audience) => set({ audience: audience as typeof form.audience })}
              options={[{ value: "Everyone", label: "Everyone" }, { value: "Staff", label: "Staff only" }]} />
          )}</Field>
          <Checkbox label="Published" description="Drafts are only seen here." checked={form.isPublished} onChange={(e) => set({ isPublished: e.target.checked })} />
          <div className="flex justify-between gap-2 border-t border-border pt-4">
            {id && me?.role !== "Agent" ? <Button variant="ghost" className="text-destructive" onClick={() => setAsking(true)}>Delete</Button> : <span />}
            <Button type="submit" loading={save.isPending}>Save</Button>
          </div>
        </Panel>
      </form>
      <Dialog open={asking} onOpenChange={setAsking}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Delete this article?</DialogTitle>
            <DialogDescription>Links to it will stop working. To hide it for now, untick Published instead.</DialogDescription>
          </DialogHeader>
          <FormError>{remove.isError && errorText(remove.error)}</FormError>
          <DialogFooter>
            <Button variant="outline" onClick={() => setAsking(false)}>Keep it</Button>
            <Button variant="destructive" loading={remove.isPending} onClick={() => remove.mutate()}>Delete</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </Page>
  );
}
