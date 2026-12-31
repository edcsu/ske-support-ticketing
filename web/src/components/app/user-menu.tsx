"use client";

import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { IconDeviceDesktop, IconLogout, IconMoon, IconSelector, IconSettings, IconSun } from "@tabler/icons-react";
import { useTheme } from "next-themes";
import { Avatar } from "@/components/glint/avatar";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuRadioGroup, DropdownMenuRadioItem,
  DropdownMenuSeparator, DropdownMenuTrigger,
} from "@/components/glint/dropdown-menu";
import { api, get } from "@/lib/api";
import { useMe } from "@/lib/queries";

export function useSignOut() {
  const client = useQueryClient();
  const router = useRouter();
  return async () => {
    await get(api.POST("/api/v1/auth/sign-out")).catch(() => {});
    router.replace("/login");
    client.clear();
  };
}

export function ThemeChoices() {
  const { theme = "system", setTheme } = useTheme();
  return (
    <DropdownMenuRadioGroup value={theme} onValueChange={setTheme}>
      <DropdownMenuRadioItem value="light"><IconSun className="size-4" /> Light</DropdownMenuRadioItem>
      <DropdownMenuRadioItem value="dark"><IconMoon className="size-4" /> Dark</DropdownMenuRadioItem>
      <DropdownMenuRadioItem value="system"><IconDeviceDesktop className="size-4" /> Same as device</DropdownMenuRadioItem>
    </DropdownMenuRadioGroup>
  );
}

/** Your name at the bottom of the sidebar, with settings, theme and sign out. */
export function UserMenu() {
  const { data: me } = useMe();
  const router = useRouter();
  const signOut = useSignOut();
  if (!me) return null;
  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        aria-label="Your account"
        className="mt-1 h-auto w-full justify-start gap-2.5 rounded-xl px-2.5 py-2 text-left font-normal group-data-[collapsible=icon]:size-8 group-data-[collapsible=icon]:border-0 group-data-[collapsible=icon]:bg-transparent group-data-[collapsible=icon]:p-0 group-data-[collapsible=icon]:shadow-none"
      >
        <Avatar name={me.name} aria-hidden className="size-8" />
        <span className="min-w-0 flex-1 leading-tight group-data-[collapsible=icon]:hidden">
          <span className="block truncate text-[13px] font-medium">{me.name}</span>
          <span className="block truncate text-xs text-muted-foreground">{me.role}</span>
        </span>
        <IconSelector className="text-muted-foreground group-data-[collapsible=icon]:hidden" aria-hidden />
      </DropdownMenuTrigger>
      <DropdownMenuContent side="top" className="w-56">
        <DropdownMenuLabel>{me.email}</DropdownMenuLabel>
        <DropdownMenuItem icon={<IconSettings />} onSelect={() => router.push("/settings")}>Settings</DropdownMenuItem>
        <DropdownMenuSeparator />
        <DropdownMenuLabel>Theme</DropdownMenuLabel>
        <ThemeChoices />
        <DropdownMenuSeparator />
        <DropdownMenuItem icon={<IconLogout />} onSelect={signOut}>Sign out</DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
