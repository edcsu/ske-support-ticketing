"use client";

import { Button } from "@/components/glint/button";

export default function ErrorPage({ retry }: { error: Error; retry: () => void }) {
  return (
    <main className="grid min-h-svh place-content-center justify-items-center gap-4 px-6 text-center">
      <h1 className="text-2xl font-medium tracking-tight">Something broke</h1>
      <p className="text-muted-foreground">Your saved work is safe. Try again, and tell us if it keeps happening.</p>
      <Button onClick={() => retry()}>Try again</Button>
    </main>
  );
}
