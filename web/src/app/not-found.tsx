"use client";

import Link from "next/link";
import { buttonVariants } from "@/components/glint/button";

export default function NotFound() {
  return (
    <main className="grid min-h-svh place-content-center justify-items-center gap-4 px-6 text-center">
      <h1 className="text-2xl font-medium tracking-tight">This page doesn&apos;t exist</h1>
      <p className="text-muted-foreground">The link may be old or have a typo.</p>
      <Link href="/" className={buttonVariants()}>Go to the start</Link>
    </main>
  );
}
