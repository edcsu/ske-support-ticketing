"use client";

import { useState, type ReactNode } from "react";
import Link from "next/link";
import { cn } from "@/lib/utils";

export interface Slice {
  name: string;
  value: number;
  color: string;
  href?: string;
}

const size = 200;
const mid = size / 2;

function point(angle: number, radius: number) {
  const a = ((angle - 90) * Math.PI) / 180;
  // Rounded, so the server and the browser draw exactly the same path.
  return `${(mid + radius * Math.cos(a)).toFixed(2)} ${(mid + radius * Math.sin(a)).toFixed(2)}`;
}

/** A piece of the ring. The round line join gives it soft corners. */
function piece(from: number, to: number, outer: number, inner: number) {
  const large = to - from > 180 ? 1 : 0;
  return `M${point(from, outer)} A${outer} ${outer} 0 ${large} 1 ${point(to, outer)} L${point(to, inner)} A${inner} ${inner} 0 ${large} 0 ${point(from, inner)} Z`;
}

/** Shares the blocks out by size. Whatever rounding leaves over goes to the largest remainders. */
function shareOut(values: number[], blocks: number) {
  const total = values.reduce((a, b) => a + b, 0);
  const exact = values.map((v) => (v / total) * blocks);
  // Anything that isn't zero gets at least one block, so it never disappears.
  const counts = exact.map((e, i) => (values[i] > 0 ? Math.max(1, Math.floor(e)) : 0));
  const order = exact.map((e, i) => ({ i, rest: e - Math.floor(e) })).sort((a, b) => b.rest - a.rest);
  let left = blocks - counts.reduce((a, b) => a + b, 0);
  for (let k = 0; left > 0; k = (k + 1) % order.length, left--) counts[order[k].i]++;
  while (left++ < 0) counts[counts.indexOf(Math.max(...counts))]--;
  return counts;
}

/**
 * A ring with a legend beside it. "smooth" draws one arc per slice,
 * "blocks" builds the ring from small tiles. The legend always holds the exact numbers.
 */
export function Ring({ slices, label, variant = "smooth", unit }: {
  slices: Slice[];
  label: string;
  variant?: "smooth" | "blocks";
  unit: ReactNode;
}) {
  const [active, setActive] = useState<number | null>(null);
  const total = slices.reduce((sum, s) => sum + s.value, 0);
  const shown = active === null ? null : slices[active];

  const paths: { d: string; index: number }[] = [];
  if (total > 0 && variant === "smooth") {
    let angle = 0;
    const gap = slices.filter((s) => s.value > 0).length > 1 ? 5 : 0.01;
    slices.forEach((s, index) => {
      const sweep = (s.value / total) * 360;
      if (s.value > 0) paths.push({ index, d: piece(angle + gap / 2, angle + Math.max(sweep - gap / 2, gap / 2 + 1), 90, 66) });
      angle += sweep;
    });
  }
  if (total > 0 && variant === "blocks") {
    const blocks = 28;
    const step = 360 / blocks;
    let at = 0;
    shareOut(slices.map((s) => s.value), blocks).forEach((count, index) => {
      for (let i = 0; i < count; i++, at++) paths.push({ index, d: piece(at * step + 2.6, (at + 1) * step - 2.6, 90, 68) });
    });
  }

  return (
    <div className="flex flex-wrap items-center justify-center gap-x-8 gap-y-5">
      <div className="relative w-44 shrink-0 sm:w-48">
        <svg viewBox={`0 0 ${size} ${size}`} role="img" aria-label={`${label}: ${slices.map((s) => `${s.name} ${s.value}`).join(", ")}`}>
          {total === 0 && <circle cx={mid} cy={mid} r={78} fill="none" stroke="var(--muted)" strokeWidth={22} />}
          {paths.map((p, i) => (
            <path
              key={i}
              d={p.d}
              fill={slices[p.index].color}
              stroke={slices[p.index].color}
              strokeWidth={5}
              strokeLinejoin="round"
              onPointerEnter={() => setActive(p.index)}
              onPointerLeave={() => setActive(null)}
              className={cn("transition-opacity duration-150 motion-reduce:transition-none", active !== null && active !== p.index && "opacity-30")}
            />
          ))}
        </svg>
        <div aria-hidden className="pointer-events-none absolute inset-0 grid place-content-center text-center">
          <span className="text-3xl font-semibold tracking-tight">{shown ? shown.value : total}</span>
          <span className="mx-auto max-w-24 truncate text-xs text-muted-foreground">{shown ? shown.name : unit}</span>
        </div>
      </div>
      <ul className="min-w-56 flex-1 text-[13px]">
        {slices.map((s, i) => {
          const row = (
            <>
              <span aria-hidden className="size-2.5 shrink-0 rounded-full" style={{ background: s.color }} />
              <span className="min-w-0 flex-1 truncate">{s.name}</span>
              <span className="font-medium tabular-nums">{s.value}</span>
              <span className="w-9 text-right text-xs text-muted-foreground tabular-nums">{total ? Math.round((s.value / total) * 100) : 0}%</span>
            </>
          );
          const look = cn("flex items-center gap-2 rounded-lg px-2 py-1.5 outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring", active === i && "bg-muted");
          return (
            <li key={s.name} onPointerEnter={() => setActive(i)} onPointerLeave={() => setActive(null)}>
              {s.href ? <Link href={s.href} className={look}>{row}</Link> : <span className={look}>{row}</span>}
            </li>
          );
        })}
      </ul>
    </div>
  );
}
