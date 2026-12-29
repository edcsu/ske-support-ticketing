"use client";

import { useState } from "react";
import { IconDownload, IconFileSpreadsheet, IconFileTypeCsv, IconFileTypePdf } from "@tabler/icons-react";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { useToast } from "@/components/glint/toast";
import { errorText } from "@/lib/api";
import { download } from "@/lib/download";
import { cn } from "@/lib/utils";

const formats = [
  { id: "xlsx", label: "Excel", icon: <IconFileSpreadsheet /> },
  { id: "csv", label: "CSV", icon: <IconFileTypeCsv /> },
  { id: "pdf", label: "PDF", icon: <IconFileTypePdf /> },
];

/** Downloads what's on screen as Excel, CSV or PDF. */
export function ExportMenu({ url, name, className }: { url: (format: string) => string; name: string; className?: string }) {
  const { toast } = useToast();
  const [busy, setBusy] = useState(false);

  const run = async (format: string) => {
    setBusy(true);
    const id = toast({ title: "Getting your file ready", variant: "loading" });
    try {
      await download(url(format), `${name}.${format}`);
      toast({ id, title: "Your file is ready", variant: "success" });
    } catch (error) {
      toast({ id, title: "Couldn't export", description: errorText(error), variant: "error" });
    } finally {
      setBusy(false);
    }
  };

  return (
    <DropdownMenu>
      <DropdownMenuTrigger disabled={busy} className={cn("h-9 rounded-full text-[13px]", className)}>
        <IconDownload aria-hidden /> Export
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        {formats.map((f) => (
          <DropdownMenuItem key={f.id} icon={f.icon} onSelect={() => run(f.id)}>
            {f.label}
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
