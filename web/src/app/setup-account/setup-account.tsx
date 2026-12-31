"use client";

import { useState, type FormEvent } from "react";
import Link from "next/link";
import { useMutation } from "@tanstack/react-query";
import { IconCircleCheck } from "@tabler/icons-react";
import { FormError } from "@/components/app/bits";
import { Logo } from "@/components/app/logo";
import { Button, buttonVariants } from "@/components/glint/button";
import { StrengthField } from "@/components/glint/strength-field";
import { api, errorText, get } from "@/lib/api";

// Length is the only thing we insist on. The rest is there to nudge.
const rules = [
  { label: "At least 10 characters", test: (v: string) => v.length >= 10 },
  { label: "14 or more is better", test: (v: string) => v.length >= 14 },
  { label: "More than one word", test: (v: string) => /\S+[\s\-_.]+\S+/.test(v) },
];

export function SetupAccount({ userId, token }: { userId: string; token: string }) {
  const [password, setPassword] = useState("");
  const [problem, setProblem] = useState("");
  const save = useMutation({
    mutationFn: () => get(api.POST("/api/v1/auth/setup", { body: { userId, token, password } })),
    onError: (error) => setProblem(errorText(error)),
  });

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (password.length < 10) return setProblem("Use at least 10 characters.");
    setProblem("");
    save.mutate();
  };

  return (
    <main className="grid min-h-svh place-items-center px-4 py-10">
      <div className="w-full max-w-sm rounded-3xl border border-border bg-card p-7 shadow-xl shadow-black/5">
        <Logo className="mb-5 size-10" />
        {!userId || !token ? (
          <>
            <h1 className="text-2xl font-semibold tracking-tight">This link isn&apos;t complete</h1>
            <p className="mt-2 text-muted-foreground">Open the whole link from your email, or ask for a new one.</p>
          </>
        ) : save.isSuccess ? (
          <div role="status">
            <IconCircleCheck className="mb-3 size-7 text-success" aria-hidden />
            <h1 className="text-2xl font-semibold tracking-tight">You&apos;re all set</h1>
            <p className="mt-1 mb-6 text-muted-foreground">Your password is saved.</p>
            <Link href="/login" className={buttonVariants({ className: "w-full" })}>Sign in</Link>
          </div>
        ) : (
          <form onSubmit={submit} className="grid gap-5">
            <div>
              <h1 className="text-2xl font-semibold tracking-tight">Pick a password</h1>
              <p className="mt-1 text-muted-foreground">You&apos;ll use it with your email to sign in.</p>
            </div>
            <FormError>{problem}</FormError>
            <StrengthField label="Password" value={password} onChange={setPassword} rules={rules} />
            <Button type="submit" loading={save.isPending}>Save password</Button>
          </form>
        )}
      </div>
    </main>
  );
}
