"use client";

import { useState, type ReactNode } from "react";
import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { ThemeProvider } from "next-themes";
import { ToastProvider } from "@/components/glint/toast";
import { ApiError } from "@/lib/api";

/** When the session has ended, go back to sign in and remember the page. */
function handleSignedOut(error: unknown) {
  if (!(error instanceof ApiError) || error.status !== 401) return;
  if (window.location.pathname === "/login") return;
  const here = window.location.pathname + window.location.search;
  // A full page load, so nothing from the last person stays in memory.
  // eslint-disable-next-line @next/next/no-location-assign-relative-destination
  window.location.assign(`/login?next=${encodeURIComponent(here)}`);
}

function makeClient() {
  return new QueryClient({
    queryCache: new QueryCache({ onError: handleSignedOut }),
    mutationCache: new MutationCache({ onError: handleSignedOut }),
    defaultOptions: {
      queries: {
        staleTime: 15_000,
        // Trying again only helps when the server or the network had a hiccup.
        retry: (count, error) => count < 2 && !(error instanceof ApiError && error.status < 500),
      },
    },
  });
}

export function Providers({ nonce, children }: { nonce?: string; children: ReactNode }) {
  const [client] = useState(makeClient);
  return (
    <ThemeProvider attribute="class" defaultTheme="system" enableSystem disableTransitionOnChange nonce={nonce}>
      <QueryClientProvider client={client}>
        <ToastProvider placement="bottom-right">{children}</ToastProvider>
      </QueryClientProvider>
    </ThemeProvider>
  );
}
