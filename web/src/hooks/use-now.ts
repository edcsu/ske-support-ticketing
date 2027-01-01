"use client";

import { useSyncExternalStore } from "react";

const step = 30_000;
const listeners = new Set<() => void>();
let timer: ReturnType<typeof setInterval> | undefined;

function subscribe(listener: () => void) {
  listeners.add(listener);
  timer ??= setInterval(() => listeners.forEach((l) => l()), step);
  return () => {
    listeners.delete(listener);
    if (!listeners.size) {
      clearInterval(timer);
      timer = undefined;
    }
  };
}

const read = () => Math.floor(Date.now() / step) * step;

/** The time now, moving every 30 seconds, so "22m left" stays right. One timer for the whole page. */
export function useNow() {
  return useSyncExternalStore(subscribe, read, read);
}
