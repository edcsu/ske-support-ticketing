import type { FileUploadContext } from "@/components/overtrue/file-upload";
import { requestedBy, toApiError } from "@/lib/api";
import type { DocumentInfo } from "@/lib/types";

export const fileTypes = ".pdf,.png,.jpg,.jpeg,.gif,.webp,.txt,.log,.csv,.docx,.xlsx,.pptx,.zip";
export const maxFileSize = 10 * 1024 * 1024;

/** Sends one file and reports progress. Fetch can't do that yet, so this uses XMLHttpRequest. */
export function uploadFile(ticketId: string, file: File, isInternal: boolean, context?: Pick<FileUploadContext, "onProgress" | "signal">) {
  return new Promise<DocumentInfo>((resolve, reject) => {
    const request = new XMLHttpRequest();
    request.open("POST", `/api/v1/tickets/${ticketId}/documents`);
    for (const [name, value] of Object.entries(requestedBy)) request.setRequestHeader(name, value);
    request.responseType = "json";
    request.upload.onprogress = (e) => e.lengthComputable && context?.onProgress((e.loaded / e.total) * 100);
    request.onload = () =>
      request.status < 300 ? resolve(request.response as DocumentInfo) : reject(toApiError(request.response, request.status));
    request.onerror = () => reject(new Error("The upload didn't get through. Try again."));
    request.onabort = () => reject(new DOMException("Stopped", "AbortError"));
    context?.signal.addEventListener("abort", () => request.abort());

    const form = new FormData();
    form.append("file", file);
    form.append("isInternal", String(isInternal));
    request.send(form);
  });
}
