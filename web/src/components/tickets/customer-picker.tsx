"use client";

import { useDeferredValue, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { IconSelector } from "@tabler/icons-react";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/glint/popover";
import { Command, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { api, get } from "@/lib/api";
import { keys } from "@/lib/queries";
import { cn } from "@/lib/utils";
import { Person } from "./badges";

export type PickedCustomer = { id: string; name: string; company: string | null };

/** Finds a customer by name, email or company. */
export function CustomerPicker({ id, value, onChange, invalid }: {
  id: string;
  value: PickedCustomer | null;
  onChange: (customer: PickedCustomer) => void;
  invalid?: boolean;
}) {
  const [open, setOpen] = useState(false);
  const [text, setText] = useState("");
  const q = useDeferredValue(text.trim());
  const found = useQuery({
    queryKey: [...keys.customers, "pick", q],
    queryFn: () => get(api.GET("/api/v1/customers", { params: { query: { Q: q || undefined, PageSize: 20 } } })),
    placeholderData: keepPreviousData,
    enabled: open,
  });
  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger id={id} aria-invalid={invalid || undefined} className={cn("h-10 w-full justify-between bg-card px-3 font-normal shadow-xs", invalid && "border-destructive")}>
        {value ? <Person name={value.name} /> : <span className="text-muted-foreground">Pick a customer</span>}
        <IconSelector className="text-muted-foreground" aria-hidden />
      </PopoverTrigger>
      <PopoverContent align="start" className="w-80 overflow-hidden p-0" aria-label="Customers">
        <Command shouldFilter={false}>
          <CommandInput value={text} onValueChange={setText} placeholder="Name, email or company" />
          <CommandList>
            {found.data?.items.length === 0 && <p className="px-4 py-6 text-center text-[13px] text-muted-foreground">Nobody found. Add them under Customers first.</p>}
            {found.isError && <p className="px-4 py-6 text-center text-[13px] text-destructive">Couldn&apos;t load customers.</p>}
            <div className="p-1">
              {found.data?.items.map((c) => (
                <CommandItem key={c.id} value={c.id} onSelect={() => { onChange(c); setOpen(false); }}>
                  <Person name={c.name} detail={c.company ?? c.email} />
                </CommandItem>
              ))}
            </div>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
