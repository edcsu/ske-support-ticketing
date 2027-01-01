"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { IconBookmark, IconPlus, IconTrash, IconUsers } from "@tabler/icons-react";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { Input } from "@/components/glint/input";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/glint/popover";
import { useToast } from "@/components/glint/toast";
import { FormError } from "@/components/app/bits";
import { api, errorText, get } from "@/lib/api";
import { keys, useLookups } from "@/lib/queries";

/** Keep a set of filters under a name, for yourself or for everyone. */
export function SavedViews({ query, open: openView }: { query: string; open: (query: string) => void }) {
  const client = useQueryClient();
  const { toast } = useToast();
  const { data: lookups } = useLookups();
  const [listOpen, setListOpen] = useState(false);
  const [adding, setAdding] = useState(false);
  const [name, setName] = useState("");
  const [isShared, setShared] = useState(false);
  const refresh = () => client.invalidateQueries({ queryKey: keys.lookups });

  const add = useMutation({
    mutationFn: () => get(api.POST("/api/v1/tickets/views", { body: { name: name.trim(), query, isShared } })),
    onSuccess: () => {
      toast({ title: "View saved", variant: "success" });
      setAdding(false);
      setName("");
      refresh();
    },
  });
  const remove = useMutation({
    mutationFn: (id: string) => get(api.DELETE("/api/v1/tickets/views/{id}", { params: { path: { id } } })),
    onSuccess: refresh,
    onError: (error) => toast({ title: "Couldn't delete", description: errorText(error), variant: "error" }),
  });
  const views = lookups?.savedViews ?? [];

  return (
    <>
      <Popover open={listOpen} onOpenChange={setListOpen}>
        <PopoverTrigger className="h-9 rounded-full px-3.5 text-[13px]">
          <IconBookmark aria-hidden /> Views
        </PopoverTrigger>
        <PopoverContent align="end" className="w-72 p-2">
          {views.length === 0 && <p className="px-2 py-3 text-[13px] text-muted-foreground">No saved views yet. Set some filters, then save them here.</p>}
          <ul>
            {views.map((v) => (
              <li key={v.id} className="flex items-center rounded-lg hover:bg-muted">
                <button type="button" className="flex min-w-0 flex-1 items-center gap-2 rounded-lg px-2 py-2 text-left text-[13px] outline-none focus-visible:ring-2 focus-visible:ring-ring" onClick={() => { setListOpen(false); openView(v.query); }}>
                  <span className="truncate">{v.name}</span>
                  {v.isShared && <IconUsers className="size-3.5 shrink-0 text-muted-foreground" aria-label="Shared with everyone" />}
                </button>
                {v.isMine && (
                  <button type="button" aria-label={`Delete ${v.name}`} onClick={() => remove.mutate(v.id)} className="mr-1 grid size-7 place-items-center rounded-md text-muted-foreground outline-none hover:text-destructive focus-visible:ring-2 focus-visible:ring-ring">
                    <IconTrash className="size-3.5" aria-hidden />
                  </button>
                )}
              </li>
            ))}
          </ul>
          <div className="mt-1 border-t border-border pt-1">
            <button type="button" onClick={() => { setListOpen(false); add.reset(); setAdding(true); }} className="flex w-full items-center gap-2 rounded-lg px-2 py-2 text-[13px] outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring">
              <IconPlus className="size-4" aria-hidden /> Save these filters
            </button>
          </div>
        </PopoverContent>
      </Popover>
      <Dialog open={adding} onOpenChange={setAdding}>
        <DialogContent>
          <form onSubmit={(e) => { e.preventDefault(); if (name.trim()) add.mutate(); }} className="grid gap-4">
            <DialogHeader>
              <DialogTitle>Save these filters</DialogTitle>
              <DialogDescription>Give them a short name so you can come back to them.</DialogDescription>
            </DialogHeader>
            <FormError>{add.isError && errorText(add.error)}</FormError>
            <Input aria-label="Name" value={name} onChange={(e) => setName(e.target.value)} placeholder="Urgent billing" maxLength={60} autoFocus />
            <Checkbox label="Share with everyone" checked={isShared} onChange={(e) => setShared(e.target.checked)} />
            <DialogFooter>
              <Button variant="outline" onClick={() => setAdding(false)}>Cancel</Button>
              <Button type="submit" loading={add.isPending} disabled={!name.trim()}>Save</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
