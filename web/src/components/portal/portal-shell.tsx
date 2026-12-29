"use client";

import { useEffect, type ReactNode } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { IconLogout, IconSettings } from "@tabler/icons-react";
import { LoadError } from "@/components/app/bits";
import { Logo } from "@/components/app/logo";
import { ThemeChoices, useSignOut } from "@/components/app/user-menu";
import { Avatar } from "@/components/glint/avatar";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger } from "@/components/glint/dropdown-menu";
import { useLiveUpdates } from "@/hooks/use-live-updates";
import { useFeatures, useMe } from "@/lib/queries";
import { cn } from "@/lib/utils";

export function PortalShell({ children }: { children: ReactNode }) {
  const router = useRouter();
  const me = useMe();
  const isStaff = !!me.data && me.data.role !== "Customer";

  useEffect(() => {
    if (isStaff) router.replace("/dashboard");
  }, [isStaff, router]);

  if (me.error) return <div className="mx-auto max-w-md p-6 pt-24"><LoadError error={me.error} retry={() => me.refetch()} /></div>;
  if (!me.data || isStaff) return <div className="min-h-svh" role="status" aria-label="Loading" />;
  return <CustomerShell name={me.data.name} email={me.data.email}>{children}</CustomerShell>;
}

function CustomerShell({ name, email, children }: { name: string; email: string; children: ReactNode }) {
  useLiveUpdates();
  const path = usePathname();
  const router = useRouter();
  const signOut = useSignOut();
  const { data: features } = useFeatures();
  const isOff = features && !features.includes("portal");
  const links = isOff ? [] : [
    { href: "/portal", label: "Tickets", active: path === "/portal" || path.startsWith("/portal/tickets") },
    ...(features?.includes("knowledge-base") ? [{ href: "/portal/help", label: "Help", active: path.startsWith("/portal/help") }] : []),
  ];
  return (
    <>
      <a href="#main" className="sr-only z-50 rounded-lg bg-card p-3 focus:not-sr-only focus:fixed focus:top-3 focus:left-3">Skip to content</a>
      <header className="sticky top-0 z-20 border-b border-border bg-background/90 backdrop-blur print:hidden">
        <div className="mx-auto flex h-16 max-w-5xl items-center gap-3 px-4 sm:gap-6 sm:px-6">
          <Link href="/portal" className="flex items-center gap-2.5 font-medium"><Logo /><span className="max-sm:sr-only">Support Desk</span></Link>
          <nav aria-label="Main" className="flex gap-1">
            {links.map((l) => (
              <Link key={l.href} href={l.href} aria-current={l.active ? "page" : undefined}
                className={cn("rounded-full px-3.5 py-1.5 text-[13px] text-muted-foreground outline-none hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring", l.active && "bg-card text-foreground ring-1 ring-border")}>
                {l.label}
              </Link>
            ))}
          </nav>
          <div className="ml-auto"><DropdownMenu>
            <DropdownMenuTrigger aria-label="Your account" className="size-9 rounded-full border-0 bg-transparent p-0 shadow-none"><Avatar name={name} aria-hidden className="size-9" /></DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-56">
              <DropdownMenuLabel>{email}</DropdownMenuLabel>
              <DropdownMenuItem icon={<IconSettings />} onSelect={() => router.push("/portal/account")}>Your account</DropdownMenuItem>
              <DropdownMenuSeparator />
              <DropdownMenuLabel>Theme</DropdownMenuLabel>
              <ThemeChoices />
              <DropdownMenuSeparator />
              <DropdownMenuItem icon={<IconLogout />} onSelect={signOut}>Sign out</DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu></div>
        </div>
      </header>
      <main id="main" tabIndex={-1} className="pt-4 outline-none">
        {isOff && path !== "/portal/account" ? <p className="px-6 py-20 text-center text-muted-foreground">The portal is closed right now. Please try again later.</p> : children}
      </main>
    </>
  );
}
