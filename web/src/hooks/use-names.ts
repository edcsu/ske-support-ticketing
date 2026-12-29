"use client";

import { useLookups, useStaff, useTeams } from "@/lib/queries";

/** Rules and the audit trail store IDs. This turns them back into names. */
export function useNames() {
  const { data: staff = [] } = useStaff();
  const { data: teams = [] } = useTeams();
  const { data: lookups } = useLookups();
  const everything = [...staff, ...teams, ...(lookups?.categories ?? []), ...(lookups?.companies ?? [])];
  const names = new Map(everything.map((x) => [x.id, x.name]));
  return (id: string) => names.get(id);
}
