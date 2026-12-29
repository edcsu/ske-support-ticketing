import createClient from "openapi-fetch";
import type { paths } from "./api-types";

/** An error from the API, with a message that is fine to show to people. */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    /** Problems per form field. */
    readonly fields: Record<string, string[]> = {},
  ) {
    super(message);
    this.name = "ApiError";
  }
}

/** Sent with every call. The API turns down changes without it, which stops other sites from faking them. */
export const requestedBy = { "X-Requested-By": "web" };

export const api = createClient<paths>({
  baseUrl: typeof window === "undefined" ? "http://localhost" : window.location.origin,
  headers: requestedBy,
});

type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> };

export function toApiError(problem: unknown, status: number) {
  const { title, detail, errors } = (problem && typeof problem === "object" ? problem : {}) as Problem;
  const first = errors && Object.values(errors).flat()[0];
  const fallback = status === 429 ? "That's a lot of requests. Wait a moment and try again." : "Something went wrong. Try again.";
  return new ApiError(detail ?? first ?? title ?? fallback, status, errors);
}

/** Waits for an API call and gives back its data, or throws an ApiError. */
export async function get<T>(call: Promise<{ data?: T; error?: unknown; response: Response }>): Promise<T> {
  const { data, error, response } = await call.catch(() => {
    throw new ApiError("Can't reach the server. Check your connection and try again.", 0);
  });
  if (!response.ok) throw toApiError(error, response.status);
  return data as T;
}

export function errorText(error: unknown) {
  return error instanceof Error ? error.message : "Something went wrong. Try again.";
}
