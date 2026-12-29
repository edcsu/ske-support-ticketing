import type { ReactNode } from "react";
import { IconLock } from "@tabler/icons-react";
import { Avatar } from "@/components/glint/avatar";
import {
  Timeline, TimelineConnector, TimelineContent, TimelineItem, TimelineMarker, TimelineRail,
} from "@/components/overtrue/event-timeline";
import { formatDateTime } from "@/lib/format";
import { cn } from "@/lib/utils";

/** Plain text with its web links made clickable. */
export function PlainText({ children, className }: { children: string; className?: string }) {
  // Split keeps the matches, so every second part is a link.
  const parts = children.split(/(https?:\/\/[^\s<>"]+[^\s<>".,;:!?)\]])/g);
  return (
    <p className={cn("text-sm leading-6 whitespace-pre-wrap [overflow-wrap:anywhere]", className)}>
      {parts.map((part, i) =>
        i % 2 ? (
          <a key={i} href={part} target="_blank" rel="noopener noreferrer nofollow" className="text-primary underline underline-offset-4">
            {part}
          </a>
        ) : (
          part
        ),
      )}
    </p>
  );
}

export interface Message {
  id: string;
  author: string;
  body: string;
  at: string;
  fromStaff: boolean;
  isInternal?: boolean;
  tag?: ReactNode;
}

/** The messages on a ticket, oldest first. Internal notes are amber, so nobody mixes them up. */
export function Conversation({ messages }: { messages: Message[] }) {
  return (
    <Timeline aria-label="Conversation">
      {messages.map((m) => (
        <TimelineItem key={m.id}>
          <TimelineRail className="w-8">
            <TimelineMarker className="size-8 border-0 shadow-none">
              <Avatar name={m.author} aria-hidden className="size-8" />
            </TimelineMarker>
            <TimelineConnector />
          </TimelineRail>
          <TimelineContent className="pt-0 pb-5">
            <article
              aria-label={`${m.isInternal ? "Internal note" : "Message"} from ${m.author}`}
              className={cn(
                "rounded-2xl border border-border px-4 py-3",
                m.fromStaff ? "bg-primary/[0.05] dark:bg-primary/10" : "bg-card",
                m.isInternal && "border-amber-300/70 bg-amber-50 dark:border-amber-400/25 dark:bg-amber-400/10",
              )}
            >
              <header className="mb-1 flex flex-wrap items-center gap-x-2 text-[13px]">
                <span className="font-medium">{m.author}</span>
                {m.isInternal && (
                  <span className="inline-flex items-center gap-1 text-xs font-medium text-amber-900 dark:text-amber-300">
                    <IconLock className="size-3.5" aria-hidden /> Internal note
                  </span>
                )}
                {m.tag}
                <time dateTime={m.at} className="ml-auto text-xs text-muted-foreground tabular-nums">{formatDateTime(m.at)}</time>
              </header>
              <PlainText>{m.body}</PlainText>
            </article>
          </TimelineContent>
        </TimelineItem>
      ))}
    </Timeline>
  );
}
