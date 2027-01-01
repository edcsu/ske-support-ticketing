"use client";

import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, get } from "./api";
import type { paths } from "./api-types";

export type TicketQuery = NonNullable<paths["/api/v1/tickets"]["get"]["parameters"]["query"]>;

/** Every cache name in one place, so refreshing the right thing is easy. */
export const keys = {
  me: ["me"],
  features: ["features"],
  staff: ["staff"],
  teams: ["teams"],
  lookups: ["lookups"],
  tickets: ["tickets"],
  ticketList: (query: TicketQuery) => ["tickets", "list", query],
  ticket: (id: string) => ["tickets", "one", id],
  activity: (id: string) => ["tickets", "one", id, "activity"],
  documents: (ticketId: string) => ["documents", ticketId],
  rating: (ticketId: string) => ["rating", ticketId],
  dashboard: ["dashboard"],
  reports: ["reports"],
  customers: ["customers"],
  alerts: ["alerts"],
  articles: ["articles"],
  rules: ["rules"],
  portal: ["portal"],
};

/** A backstop for when the live connection drops. */
const everyMinute = 60_000;

export const useMe = () => useQuery({ queryKey: keys.me, queryFn: () => get(api.GET("/api/v1/auth/me")), staleTime: 300_000 });

export const useFeatures = () =>
  useQuery({ queryKey: keys.features, queryFn: () => get(api.GET("/api/v1/features")), staleTime: 60_000 });

/** Is a feature switched on? Undefined while we don't know yet. */
export function useFeature(key: string) {
  const { data } = useFeatures();
  return data?.includes(key);
}

export const useStaff = () =>
  useQuery({ queryKey: keys.staff, queryFn: () => get(api.GET("/api/v1/staff")), staleTime: 60_000 });

export const useTeams = () =>
  useQuery({ queryKey: keys.teams, queryFn: () => get(api.GET("/api/v1/staff/teams")), staleTime: 60_000 });

export const useLookups = () =>
  useQuery({ queryKey: keys.lookups, queryFn: () => get(api.GET("/api/v1/tickets/lookups")), staleTime: 60_000 });

export const useTickets = (query: TicketQuery, enabled = true) =>
  useQuery({
    queryKey: keys.ticketList(query),
    queryFn: () => get(api.GET("/api/v1/tickets", { params: { query } })),
    placeholderData: keepPreviousData,
    refetchInterval: everyMinute,
    enabled,
  });

export const useTicket = (id: string) =>
  useQuery({
    queryKey: keys.ticket(id),
    queryFn: () => get(api.GET("/api/v1/tickets/{id}", { params: { path: { id } } })),
    refetchInterval: everyMinute,
  });

export const useDocuments = (ticketId: string) =>
  useQuery({
    queryKey: keys.documents(ticketId),
    queryFn: () => get(api.GET("/api/v1/tickets/{ticketId}/documents", { params: { path: { ticketId } } })),
  });

/** Call this after changing tickets, so every list and number catches up. */
export function useRefreshTickets() {
  const client = useQueryClient();
  return () =>
    Promise.all([
      client.invalidateQueries({ queryKey: keys.tickets }),
      client.invalidateQueries({ queryKey: keys.dashboard }),
    ]);
}
