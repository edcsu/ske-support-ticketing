import { useSyncExternalStore } from "react";

const query = "(max-width: 767px)";

function watch(onChange: () => void) {
  const media = window.matchMedia(query);
  media.addEventListener("change", onChange);
  return () => media.removeEventListener("change", onChange);
}

/** Is the screen phone sized? The server can't know, so it says no. */
export function useIsMobile() {
  return useSyncExternalStore(watch, () => window.matchMedia(query).matches, () => false);
}
