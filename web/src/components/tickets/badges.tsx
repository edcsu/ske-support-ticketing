"use client";

import {
  IconAlertTriangle, IconArrowDown, IconArrowUp, IconCircleCheck, IconCircleDashed, IconCircleDot,
  IconCircleX, IconClock, IconClockExclamation, IconEqual, IconHourglassHigh, IconMail, IconMessageCircle, IconPhone,
  IconPlayerPause, IconWorld, type Icon,
} from "@tabler/icons-react";
import { Avatar } from "@/components/glint/avatar";
import { useNow } from "@/hooks/use-now";
import { slaState, type SlaState } from "@/lib/format";
import type { TicketChannel, TicketPriority, TicketStatus } from "@/lib/types";
import { cn } from "@/lib/utils";

const chip = "inline-flex align-middle h-6 w-fit shrink-0 items-center gap-1 rounded-full px-2 text-xs font-medium whitespace-nowrap [&_svg]:size-3.5";

const amber = "bg-amber-100 text-amber-900 dark:bg-amber-400/15 dark:text-amber-300";
const red = "bg-red-100 text-red-800 dark:bg-red-400/15 dark:text-red-300";

export const statusLook: Record<TicketStatus, { icon: Icon; className: string; color: string }> = {
  New: { icon: IconCircleDashed, className: "bg-violet-100 text-violet-800 dark:bg-violet-400/15 dark:text-violet-300", color: "var(--chart-4)" },
  Open: { icon: IconCircleDot, className: "bg-blue-100 text-blue-800 dark:bg-blue-400/15 dark:text-blue-300", color: "var(--chart-1)" },
  Pending: { icon: IconPlayerPause, className: amber, color: "var(--chart-3)" },
  Resolved: { icon: IconCircleCheck, className: "bg-emerald-100 text-emerald-900 dark:bg-emerald-400/15 dark:text-emerald-300", color: "var(--chart-2)" },
  Closed: { icon: IconCircleX, className: "bg-muted text-muted-foreground", color: "var(--muted-foreground)" },
};

export function StatusBadge({ status, className }: { status: TicketStatus; className?: string }) {
  const { icon: Icon, className: look } = statusLook[status];
  return (
    <span className={cn(chip, look, className)}>
      <Icon aria-hidden />
      {status}
    </span>
  );
}

export const priorityLook: Record<TicketPriority, { icon: Icon; className: string; color: string }> = {
  Urgent: { icon: IconAlertTriangle, className: "text-red-700 dark:text-red-400", color: "#dc2626" },
  High: { icon: IconArrowUp, className: "text-orange-700 dark:text-orange-400", color: "#ea6a12" },
  Medium: { icon: IconEqual, className: "text-amber-800 dark:text-amber-300", color: "#d29a0c" },
  Low: { icon: IconArrowDown, className: "text-muted-foreground", color: "#7c8493" },
};

export function PriorityLabel({ priority, className }: { priority: TicketPriority; className?: string }) {
  const { icon: Icon, className: look } = priorityLook[priority];
  return (
    <span className={cn("inline-flex items-center gap-1 align-middle text-xs font-medium whitespace-nowrap", look, className)}>
      <Icon aria-hidden className="size-3.5" />
      {priority}
    </span>
  );
}

const slaLook: Record<SlaState, { icon: Icon; className: string }> = {
  none: { icon: IconCircleCheck, className: "px-0 text-muted-foreground" },
  paused: { icon: IconPlayerPause, className: "px-0 text-muted-foreground" },
  ok: { icon: IconClock, className: "px-0 text-foreground/80" },
  soon: { icon: IconHourglassHigh, className: amber },
  overdue: { icon: IconClockExclamation, className: red },
};

type SlaTicket = Parameters<typeof slaState>[0];

/** Time left on the deadline. Amber when it's close, red when it's late. */
export function SlaBadge({ ticket, className }: { ticket: SlaTicket; className?: string }) {
  const { state, text, title } = slaState(ticket, useNow());
  const { icon: Icon, className: look } = slaLook[state];
  return (
    <span className={cn(chip, "tabular-nums", look, className)} data-sla={state} title={title} suppressHydrationWarning>
      <Icon aria-hidden />
      {text}
    </span>
  );
}

export const channelIcons: Record<TicketChannel, Icon> = {
  Email: IconMail,
  Chat: IconMessageCircle,
  Phone: IconPhone,
  Web: IconWorld,
};

export function ChannelLabel({ channel }: { channel: TicketChannel }) {
  const Icon = channelIcons[channel];
  return (
    <span className="inline-flex items-center gap-1.5">
      <Icon aria-hidden className="size-4 text-muted-foreground" />
      {channel}
    </span>
  );
}

/** Coloured initials with a name beside them. */
export function Person({ name, detail, className }: { name: string | null | undefined; detail?: string | null; className?: string }) {
  if (!name) return <span className="text-muted-foreground">Unassigned</span>;
  return (
    <span className={cn("inline-flex max-w-full min-w-0 items-center gap-2 align-middle", className)}>
      <Avatar name={name} size="sm" aria-hidden />
      <span className="min-w-0">
        <span className="block truncate">{name}</span>
        {detail && <span className="block truncate text-xs text-muted-foreground">{detail}</span>}
      </span>
    </span>
  );
}
