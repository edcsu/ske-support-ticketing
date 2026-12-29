"use client";

import { useEffect, useRef, useState } from "react";
import { IconSearch } from "@tabler/icons-react";
import { cn } from "@/lib/utils";

/** A search box that waits until you stop typing. */
export function SearchField({ value, onChange, label, placeholder = label, className }: {
  value: string;
  onChange: (text: string) => void;
  label: string;
  placeholder?: string;
  className?: string;
}) {
  const [text, setText] = useState(value);
  const [seen, setSeen] = useState(value);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  // It changed from outside, like the back button or a saved view.
  if (value !== seen) {
    setSeen(value);
    if (value !== text.trim()) setText(value);
  }
  useEffect(() => () => clearTimeout(timer.current), []);

  return (
    <label className={cn("flex h-9 min-w-40 flex-1 items-center gap-2 rounded-full bg-muted px-3.5 focus-within:ring-[3px] focus-within:ring-ring/30", className)}>
      <IconSearch className="size-4 shrink-0 text-muted-foreground" aria-hidden />
      <span className="sr-only">{label}</span>
      <input
        type="search"
        value={text}
        placeholder={placeholder}
        onChange={(e) => {
          setText(e.target.value);
          clearTimeout(timer.current);
          timer.current = setTimeout(() => onChange(e.target.value.trim()), 300);
        }}
        className="min-w-0 flex-1 bg-transparent text-[13px] outline-none placeholder:text-muted-foreground"
      />
    </label>
  );
}
