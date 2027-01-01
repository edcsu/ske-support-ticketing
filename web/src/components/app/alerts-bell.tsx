"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { NotificationCenterPopover, type NotificationItem } from "@/components/overtrue/notification-center";
import { api, get } from "@/lib/api";
import { keys } from "@/lib/queries";
import type { AlertInfo, AlertKind } from "@/lib/types";

// Which of the bell's icons fits each kind of alert.
const kinds: Record<AlertKind, string> = {
  Assigned: "assignment",
  Mentioned: "mention",
  Replied: "comment",
  Due: "alert",
  Other: "system",
};

const toItem = (alert: AlertInfo): NotificationItem => ({
  id: alert.id,
  title: alert.title,
  body: alert.body ?? undefined,
  time: new Date(alert.createdAtUtc),
  read: alert.isRead,
  kind: kinds[alert.kind],
  href: alert.href,
});

const tabs = [
  { id: "mentions", label: "Mentions", filter: (n: NotificationItem) => n.kind === "mention" },
];

/** The bell in the top bar. New alerts arrive over the live connection. */
export function AlertsBell() {
  const router = useRouter();
  const client = useQueryClient();
  const [open, setOpen] = useState(false);
  const { data } = useQuery({
    queryKey: keys.alerts,
    queryFn: () => get(api.GET("/api/v1/notifications")),
    refetchInterval: 60_000,
  });
  const markRead = useMutation({
    mutationFn: (ids: string[] | null) => get(api.POST("/api/v1/notifications/read", { body: { ids } })),
    onSettled: () => client.invalidateQueries({ queryKey: keys.alerts }),
  });

  return (
    <NotificationCenterPopover
      open={open}
      onOpenChange={setOpen}
      unreadCount={data?.unread}
      notifications={(data?.items ?? []).map(toItem)}
      onNotificationsChange={(_, change) => {
        if (change.type === "read") markRead.mutate(change.ids);
      }}
      onMarkAllRead={() => markRead.mutate(null)}
      onOpen={(item) => {
        setOpen(false);
        if (item.href) router.push(item.href);
      }}
      tabs={tabs}
      triggerClassName="rounded-full"
    />
  );
}
