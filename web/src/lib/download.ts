import { requestedBy, toApiError } from "./api";

/** Fetches a file and saves it. Using fetch means a refusal shows a message instead of a broken page. */
export async function download(url: string, fallbackName: string) {
  const response = await fetch(url, { headers: requestedBy });
  if (!response.ok) throw toApiError(await response.json().catch(() => null), response.status);

  const header = response.headers.get("Content-Disposition") ?? "";
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header)?.[1];
  const plain = /filename="?([^";]+)"?/i.exec(header)?.[1];
  const link = document.createElement("a");
  link.href = URL.createObjectURL(await response.blob());
  link.download = encoded ? decodeURIComponent(encoded) : (plain ?? fallbackName);
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10_000);
}
