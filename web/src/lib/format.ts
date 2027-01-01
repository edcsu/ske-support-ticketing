const minute = 60_000;

/** "3h 40m", "2d 4h", "22m". Two parts at most, so it stays easy to scan. */
export function formatDuration(minutes: number) {
  const total = Math.max(0, Math.round(minutes));
  const days = Math.floor(total / 1440);
  const hours = Math.floor((total % 1440) / 60);
  const mins = total % 60;
  if (days) return hours ? `${days}d ${hours}h` : `${days}d`;
  if (hours) return mins ? `${hours}h ${mins}m` : `${hours}h`;
  return `${mins}m`;
}

/** "9m", "3h", "2d" since a moment. */
export function formatAgo(date: string, now: number) {
  const mins = Math.max(0, Math.floor((now - Date.parse(date)) / minute));
  if (mins < 1) return "now";
  if (mins < 60) return `${mins}m`;
  if (mins < 1440) return `${Math.floor(mins / 60)}h`;
  if (mins < 43_200) return `${Math.floor(mins / 1440)}d`;
  return formatDay(date);
}

/** "7 Dec", or "7 Dec 2025" when it's another year. */
export function formatDay(date: string | Date) {
  const d = new Date(date);
  const sameYear = d.getFullYear() === new Date().getFullYear();
  return d.toLocaleDateString("en-GB", { day: "numeric", month: "short", year: sameYear ? undefined : "numeric" });
}

/** "7 Dec, 14:05" */
export function formatDateTime(date: string | Date) {
  const d = new Date(date);
  return `${formatDay(d)}, ${d.toLocaleTimeString("en-GB", { hour: "2-digit", minute: "2-digit" })}`;
}

export function formatSize(bytes: number) {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

export function formatPercent(part: number, whole: number) {
  return whole ? `${Math.round((part / whole) * 100)}%` : "–";
}

/** A local day as yyyy-mm-dd, for links and date fields. */
export function toDateKey(date: Date) {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** Reads yyyy-mm-dd as a local day. */
export function fromDateKey(key: string) {
  const [year, month, day] = key.split("-").map(Number);
  return new Date(year, month - 1, day);
}

export function addDays(date: Date, days: number) {
  const next = new Date(date);
  next.setDate(next.getDate() + days);
  return next;
}

export type SlaState = "none" | "paused" | "ok" | "soon" | "overdue";

/** Where a ticket stands against its deadline. Pending pauses the clock, and finished tickets have none. */
export function slaState(
  ticket: { status: string; dueAtUtc: string; dueSoonAtUtc: string; pausedAtUtc: string | null },
  now: number,
): { state: SlaState; text: string; title?: string } {
  if (ticket.status === "Resolved" || ticket.status === "Closed") return { state: "none", text: "Done" };
  const due = Date.parse(ticket.dueAtUtc);
  if (ticket.pausedAtUtc) {
    const left = (due - Date.parse(ticket.pausedAtUtc)) / minute;
    return { state: "paused", text: "Paused", title: left > 0 ? `${formatDuration(left)} left when it starts again` : undefined };
  }
  const left = (due - now) / minute;
  if (left <= 0) return { state: "overdue", text: `${formatDuration(-left)} overdue` };
  return { state: now >= Date.parse(ticket.dueSoonAtUtc) ? "soon" : "ok", text: `${formatDuration(left)} left` };
}
