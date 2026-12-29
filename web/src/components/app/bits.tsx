"use client";

import { useId, type ComponentProps, type ReactNode } from "react";
import { IconAlertCircle, IconRefresh } from "@tabler/icons-react";
import { Button } from "@/components/glint/button";
import { Label } from "@/components/glint/label";
import { errorText } from "@/lib/api";
import { cn } from "@/lib/utils";

/** The white rounded card everything sits on. */
export function Panel({ title, actions, className, children, ...props }: Omit<ComponentProps<"section">, "title"> & { title?: ReactNode; actions?: ReactNode }) {
  return (
    <section
      {...props}
      className={cn("rounded-2xl border border-border bg-card p-4 text-card-foreground shadow-[0_1px_2px_rgb(0_0_0/0.03)] sm:p-5", className)}
    >
      {(title || actions) && (
        <div className="mb-4 flex min-h-8 flex-wrap items-center justify-between gap-2">
          <h2 className="text-[15px] font-medium tracking-tight">{title}</h2>
          {actions}
        </div>
      )}
      {children}
    </section>
  );
}

/** Shown when something failed to load. */
export function LoadError({ error, retry }: { error: unknown; retry?: () => void }) {
  return (
    <div role="alert" className="flex flex-col items-center gap-3 rounded-2xl border border-dashed border-border bg-card px-6 py-12 text-center">
      <IconAlertCircle className="size-6 text-destructive" aria-hidden />
      <p>{errorText(error)}</p>
      {retry && (
        <Button variant="outline" startIcon={<IconRefresh />} onClick={retry}>
          Try again
        </Button>
      )}
    </div>
  );
}

/** A red message at the top of a form. */
export function FormError({ children }: { children?: ReactNode }) {
  if (!children) return null;
  return (
    <p role="alert" className="flex items-start gap-2 rounded-xl border border-destructive/30 bg-destructive/10 px-3 py-2.5 text-sm text-destructive">
      <IconAlertCircle className="mt-0.5 size-4 shrink-0" aria-hidden />
      {children}
    </p>
  );
}

/** A label, a control and its error. The control gets the id it should use. */
export function Field({
  label, hint, error, required, optional, className, children,
}: {
  label: ReactNode;
  hint?: ReactNode;
  error?: ReactNode;
  required?: boolean;
  optional?: boolean;
  className?: string;
  children: (id: string) => ReactNode;
}) {
  const id = useId();
  return (
    <div className={cn("grid content-start gap-1.5", className)}>
      <Label htmlFor={id} hint={hint} required={required} optional={optional}>
        {label}
      </Label>
      {children(id)}
      {error && <p role="alert" className="text-xs text-destructive">{error}</p>}
    </div>
  );
}

export function Textarea({ className, ...props }: ComponentProps<"textarea">) {
  return (
    <textarea
      {...props}
      className={cn(
        "min-h-24 w-full rounded-xl border border-input bg-background px-3 py-2.5 text-sm leading-6 outline-none transition-[border-color,box-shadow] placeholder:text-muted-foreground hover:border-foreground/25 focus:border-ring focus:ring-[3px] focus:ring-ring/25 aria-invalid:border-destructive",
        className,
      )}
    />
  );
}

/** Grey blocks while something loads. */
export function Loading({ rows = 5, className }: { rows?: number; className?: string }) {
  return (
    <div role="status" aria-label="Loading" className={cn("grid gap-3", className)}>
      {Array.from({ length: rows }, (_, i) => (
        <div key={i} className="h-9 animate-pulse rounded-lg bg-muted motion-reduce:animate-none" />
      ))}
    </div>
  );
}

/** The gap and width every page shares. */
export function Page({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cn("mx-auto grid w-full grid-cols-[minmax(0,1fr)] max-w-[1440px] gap-5 px-4 pt-2 pb-10 sm:px-6", className)}>{children}</div>;
}
