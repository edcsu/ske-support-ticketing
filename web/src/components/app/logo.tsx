import { IconTicket } from "@tabler/icons-react";
import { cn } from "@/lib/utils";

export function Logo({ className }: { className?: string }) {
  return (
    <span aria-hidden className={cn("grid size-8 shrink-0 place-items-center rounded-[10px] bg-[#2563eb] text-white", className)}>
      <IconTicket className="size-5" stroke={1.9} />
    </span>
  );
}
