import type { ReactNode } from "react";
import { IconArrowDownRight, IconArrowRight, IconArrowUpRight } from "@tabler/icons-react";
import { cn } from "@/lib/utils";

/** A number with how it compares to the stretch before. `goodWhen` says which way is good news. */
export function StatCard({ title, value, now, before, goodWhen, note }: {
  title: string;
  value: ReactNode;
  now?: number;
  before?: number;
  goodWhen?: "up" | "down";
  note: string;
}) {
  const change = now !== undefined && before ? Math.round(((now - before) / before) * 100) : null;
  const Arrow = !change ? IconArrowRight : change > 0 ? IconArrowUpRight : IconArrowDownRight;
  const good = change && goodWhen ? change > 0 === (goodWhen === "up") : null;
  return (
    <section className="grid content-between gap-3 rounded-2xl border border-border bg-gradient-to-br from-card to-primary/[0.04] p-4 shadow-[0_1px_2px_rgb(0_0_0/0.03)] sm:p-5">
      <div>
        <p className="flex items-baseline gap-2">
          <span className="text-[26px] leading-8 font-semibold tracking-tight">{value}</span>
          {change !== null && (
            <span className={cn("inline-flex items-center gap-0.5 text-xs font-medium tabular-nums", good === true && "text-success", good === false && "text-destructive", good === null && "text-muted-foreground")}>
              <Arrow className="size-3.5" aria-hidden />
              {Math.abs(change)}%<span className="sr-only"> {change > 0 ? "up" : change < 0 ? "down" : "no change"}</span>
            </span>
          )}
        </p>
        <h2 className="mt-1 text-sm">{title}</h2>
      </div>
      <p className="text-xs text-muted-foreground">{note}</p>
    </section>
  );
}
