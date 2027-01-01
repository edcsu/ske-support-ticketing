"use client";

import { useEffect, type ReactNode } from "react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import {
  IconAdjustments, IconBolt, IconBook2, IconChartBar, IconLayoutDashboard, IconPlus, IconSettings, IconTicket, IconUsers,
} from "@tabler/icons-react";
import { buttonVariants } from "@/components/glint/button";
import {
  Sidebar, SidebarContent, SidebarFooter, SidebarGroup, SidebarHeader, SidebarInset, SidebarMenu, SidebarMenuBadge,
  SidebarMenuButton, SidebarMenuItem, SidebarProvider, SidebarTrigger, useSidebar,
} from "@/components/ui/sidebar";
import { useLiveUpdates } from "@/hooks/use-live-updates";
import { useFeatures, useMe, useTickets } from "@/lib/queries";
import type { UserRole } from "@/lib/types";
import { AlertsBell } from "./alerts-bell";
import { LoadError } from "./bits";
import { Logo } from "./logo";
import { SearchBox } from "./search-box";
import { UserMenu } from "./user-menu";

type NavItem = { href: string; label: string; icon: ReactNode; roles?: UserRole[]; feature?: string };

const mainNav: NavItem[] = [
  { href: "/dashboard", label: "Dashboard", icon: <IconLayoutDashboard /> },
  { href: "/tickets", label: "Tickets", icon: <IconTicket /> },
  { href: "/customers", label: "Customers", icon: <IconUsers /> },
  { href: "/knowledge-base", label: "Knowledge base", icon: <IconBook2 />, feature: "knowledge-base" },
  { href: "/automation", label: "Automation", icon: <IconBolt />, roles: ["Manager", "Admin"], feature: "automation" },
  { href: "/reports", label: "Reports", icon: <IconChartBar />, roles: ["Manager", "Admin"] },
];

const bottomNav: NavItem[] = [
  { href: "/admin", label: "Admin", icon: <IconAdjustments />, roles: ["Admin"] },
  { href: "/settings", label: "Settings", icon: <IconSettings /> },
];

function NavList({ items, badges = {} }: { items: NavItem[]; badges?: Record<string, number | undefined> }) {
  const path = usePathname();
  const { data: me } = useMe();
  const { data: features } = useFeatures();
  const { setOpenMobile } = useSidebar();

  const shown = items.filter(
    (item) => (!item.roles || (me && item.roles.includes(me.role))) && (!item.feature || features?.includes(item.feature)),
  );
  return (
    <SidebarMenu className="gap-1">
      {shown.map((item) => {
        const active = path === item.href || path.startsWith(`${item.href}/`);
        return (
          <SidebarMenuItem key={item.href}>
            <SidebarMenuButton
              asChild
              isActive={active}
              tooltip={item.label}
              className="h-9 rounded-xl px-3 data-[active=true]:shadow-[0_0_0_1px_var(--border),0_1px_2px_rgb(0_0_0/0.04)] data-[active=true]:[&>svg]:text-primary"
            >
              <Link href={item.href} aria-current={active ? "page" : undefined} onClick={() => setOpenMobile(false)}>
                {item.icon}
                <span>{item.label}</span>
              </Link>
            </SidebarMenuButton>
            {!!badges[item.href] && (
              <SidebarMenuBadge className="top-2 right-2 rounded-full bg-primary/10 text-primary peer-data-[active=true]/menu-button:text-primary">
                {badges[item.href]}
              </SidebarMenuBadge>
            )}
          </SidebarMenuItem>
        );
      })}
    </SidebarMenu>
  );
}

export function AppShell({ children }: { children: ReactNode }) {
  const router = useRouter();
  const me = useMe();
  const isCustomer = me.data?.role === "Customer";

  // Customers have their own pages.
  useEffect(() => {
    if (isCustomer) router.replace("/portal");
  }, [isCustomer, router]);

  if (me.error) return <div className="mx-auto max-w-md p-6 pt-24"><LoadError error={me.error} retry={() => me.refetch()} /></div>;
  if (!me.data || isCustomer) return <div className="min-h-svh" role="status" aria-label="Loading" />;
  return <StaffShell>{children}</StaffShell>;
}

function StaffShell({ children }: { children: ReactNode }) {
  useLiveUpdates();
  // The badge shows how many running tickets are yours.
  const mine = useTickets({ Tab: "Active", Agent: ["me"], pageSize: 1 });
  return (
    <SidebarProvider>
      <a href="#main" className="sr-only z-50 rounded-lg bg-card p-3 focus:not-sr-only focus:fixed focus:top-3 focus:left-3">
        Skip to content
      </a>
      <Sidebar collapsible="icon" className="border-0! print:hidden">
        <SidebarHeader className="p-3">
          <Link href="/dashboard" className="flex items-center gap-2.5 rounded-xl px-1.5 py-2 group-data-[collapsible=icon]:px-0">
            <Logo />
            <span className="min-w-0 leading-tight group-data-[collapsible=icon]:hidden">
              <span className="block text-sm font-medium">Support Desk</span>
              <span className="block text-xs text-muted-foreground">Customer support</span>
            </span>
          </Link>
        </SidebarHeader>
        <SidebarContent>
          <SidebarGroup className="px-3">
            <NavList items={mainNav} badges={{ "/tickets": mine.data?.total }} />
          </SidebarGroup>
        </SidebarContent>
        <SidebarFooter className="p-3">
          <NavList items={bottomNav} />
          <UserMenu />
        </SidebarFooter>
      </Sidebar>
      <SidebarInset className="min-w-0">
        <header className="sticky top-0 z-20 flex h-16 items-center gap-2 bg-background/90 px-4 backdrop-blur sm:px-6 print:hidden">
          <SidebarTrigger className="-ml-1.5" />
          <div className="ml-auto flex items-center gap-2">
            <SearchBox />
            <AlertsBell />
            <Link href="/tickets/new" className={buttonVariants()} aria-label="New ticket">
              <IconPlus aria-hidden />
              <span className="max-sm:hidden">New ticket</span>
            </Link>
          </div>
        </header>
        <div id="main" tabIndex={-1} className="flex-1 outline-none">
          {children}
        </div>
      </SidebarInset>
    </SidebarProvider>
  );
}
