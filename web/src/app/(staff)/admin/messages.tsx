"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconRefresh } from "@tabler/icons-react";
import { LoadError, Loading, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { useToast } from "@/components/glint/toast";
import { api, errorText, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";

const key = ["outbox"];

/** Events that failed too many times. Fix the cause, then try them again. */
export function MessagesSection() {
  const client = useQueryClient();
  const { toast } = useToast();
  const messages = useQuery({ queryKey: key, queryFn: () => get(api.GET("/api/v1/admin/outbox")), refetchInterval: 30_000 });
  const retry = useMutation({
    mutationFn: (id: string) => get(api.POST("/api/v1/admin/outbox/{id}/retry", { params: { path: { id } } })),
    onSuccess: () => toast({ title: "Trying again", variant: "success" }),
    onError: (error) => toast({ title: "Couldn't retry", description: errorText(error), variant: "error" }),
    onSettled: () => client.invalidateQueries({ queryKey: key }),
  });
  return (
    <Panel title="Stuck messages">
      <p className="mb-4 text-[13px] text-muted-foreground">Alerts, emails and rules run from a queue. After 10 failed tries a message waits here for you.</p>
      {messages.isError ? <LoadError error={messages.error} retry={() => messages.refetch()} /> : messages.isPending ? <Loading rows={3} /> : (
        <>
          <p className="mb-2">{messages.data.waiting ? `${messages.data.waiting} waiting in the queue.` : "The queue is empty."}</p>
          {messages.data.parked.length === 0 ? <p className="text-muted-foreground">Nothing is stuck.</p> : (
            <ul className="divide-y divide-border">
              {messages.data.parked.map((m) => (
                <li key={m.id} className="flex items-start gap-3 py-3">
                  <div className="min-w-0 flex-1">
                    <p className="font-medium">{m.type}</p>
                    <p className="text-xs text-muted-foreground">{formatDateTime(m.occurredAtUtc)}, tried {m.attempts} times</p>
                    {m.lastError && <p className="mt-1 text-[13px] text-destructive [overflow-wrap:anywhere]">{m.lastError}</p>}
                  </div>
                  <Button size="sm" variant="outline" startIcon={<IconRefresh />} disabled={retry.isPending} onClick={() => retry.mutate(m.id)}>Try again</Button>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </Panel>
  );
}
