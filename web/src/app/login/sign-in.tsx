"use client";

import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { LoginForm } from "@/components/glint/login-form";
import { api, get } from "@/lib/api";
import { keys } from "@/lib/queries";

/** Only paths on this site. "//evil.example" and "/\evil.example" would leave it. */
function safePath(path: string | undefined) {
  return path && /^\/(?![/\\])/.test(path) ? path : undefined;
}

export function SignIn({ next }: { next?: string }) {
  const router = useRouter();
  const client = useQueryClient();
  return (
    <main className="grid min-h-svh place-items-center px-4 py-10">
      <LoginForm
        title="Welcome back"
        description="Sign in to Support Desk."
        minPasswordLength={1}
        onSubmit={async ({ email, password, remember }) => {
          const me = await get(api.POST("/api/v1/auth/sign-in", { body: { email, password, rememberMe: remember } }));
          client.clear();
          client.setQueryData(keys.me, me);
          const home = me.role === "Customer" ? "/portal" : "/dashboard";
          const wanted = safePath(next);
          // Staff pages and portal pages don't mix, so only go back to one that fits.
          const fits = wanted && wanted.startsWith("/portal") === (me.role === "Customer");
          router.replace(fits ? wanted : home);
        }}
      />
    </main>
  );
}
