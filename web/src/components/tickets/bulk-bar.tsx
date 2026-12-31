"use client";

import { useMutation } from "@tanstack/react-query";
import { IconChevronDown, IconX } from "@tabler/icons-react";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { useToast } from "@/components/glint/toast";
import { api, errorText, get } from "@/lib/api";
import { useRefreshTickets, useStaff } from "@/lib/queries";
import { priorities, statuses, type UpdateTickets } from "@/lib/types";
import { PriorityLabel, StatusBadge } from "./badges";

const noChange: Omit<UpdateTickets, "ids"> = {
  status: null, priority: null, setAssignee: false, assigneeId: null, setTeam: false, teamId: null, tags: null,
};

/** Changes one or more tickets, and says what happened. */
export function useUpdateTickets() {
  const { toast } = useToast();
  const refresh = useRefreshTickets();
  return useMutation({
    mutationFn: ({ ids, ...change }: { ids: string[] } & Partial<UpdateTickets>) =>
      get(api.PATCH("/api/v1/tickets", { body: { ...noChange, ...change, ids } })),
    onSuccess: ({ changed, problems }) => {
      if (problems.length) {
        toast({
          title: changed ? `${changed} changed, ${problems.length} couldn't be` : "That change isn't allowed",
          description: problems.slice(0, 3).join(" "),
          variant: changed ? "warning" : "error",
          duration: 8000,
        });
      }
    },
    onError: (error) => toast({ title: "Couldn't save", description: errorText(error), variant: "error" }),
    onSettled: refresh,
  });
}

function Choice({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger className="h-8 rounded-full px-3 text-[13px]">
        {label} <IconChevronDown className="size-3.5! text-muted-foreground" aria-hidden />
      </DropdownMenuTrigger>
      <DropdownMenuContent className="max-h-80 overflow-y-auto">{children}</DropdownMenuContent>
    </DropdownMenu>
  );
}

/** Shows up when tickets are ticked, to change them all at once. */
export function BulkBar({ ids, clear }: { ids: string[]; clear: () => void }) {
  const update = useUpdateTickets();
  const { toast } = useToast();
  const { data: staff = [] } = useStaff();

  const apply = (change: Partial<UpdateTickets>) =>
    update.mutate({ ids, ...change }, {
      onSuccess: ({ changed, problems }) => {
        if (!problems.length) toast({ title: `${changed} ${changed === 1 ? "ticket" : "tickets"} changed`, variant: "success" });
        clear();
      },
    });

  return (
    <div role="region" aria-label="Change the chosen tickets" aria-busy={update.isPending} className="flex flex-wrap items-center gap-2 rounded-xl bg-primary/8 px-3 py-2">
      <span className="mr-1 text-[13px] font-medium tabular-nums">{ids.length} chosen</span>
      <Choice label="Assign to">
        <DropdownMenuItem onSelect={() => apply({ setAssignee: true, assigneeId: null })}>Nobody</DropdownMenuItem>
        {staff.filter((s) => s.isActive).map((s) => (
          <DropdownMenuItem key={s.id} onSelect={() => apply({ setAssignee: true, assigneeId: s.id })}>{s.name}</DropdownMenuItem>
        ))}
      </Choice>
      <Choice label="Status">
        {statuses.filter((s) => s !== "New").map((s) => (
          <DropdownMenuItem key={s} onSelect={() => apply({ status: s })}><StatusBadge status={s} /></DropdownMenuItem>
        ))}
      </Choice>
      <Choice label="Priority">
        {priorities.map((p) => (
          <DropdownMenuItem key={p} onSelect={() => apply({ priority: p })}><PriorityLabel priority={p} /></DropdownMenuItem>
        ))}
      </Choice>
      <button type="button" onClick={clear} className="ml-auto inline-flex h-8 items-center gap-1 rounded-full px-2.5 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring">
        <IconX className="size-3.5" aria-hidden /> Clear
      </button>
    </div>
  );
}
