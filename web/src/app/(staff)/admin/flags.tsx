"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { IconPlus, IconX } from "@tabler/icons-react";
import { FormError, LoadError, Loading, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { useToast } from "@/components/glint/toast";
import { MultiSelect } from "@/components/overtrue/multi-select";
import { Switch } from "@/components/ui/switch";
import { api, errorText, get } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { keys, useLookups, useStaff } from "@/lib/queries";
import type { FlagAttribute, FlagDetails } from "@/lib/types";

const flagsKey = ["flags"];
const attributes: { value: FlagAttribute; label: string }[] = [
  { value: "Role", label: "Role" },
  { value: "User", label: "Person" },
  { value: "Company", label: "Company" },
  { value: "Environment", label: "Environment" },
];
const plain = (values: string[]) => values.map((v) => ({ value: v, label: v }));
const toPercent = (text: string) => Math.min(100, Math.max(0, Math.round(Number(text) || 0)));

function useSaveFlag() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ key, isEnabled, rollout, rules }: FlagDetails) =>
      get(api.PUT("/api/v1/admin/flags/{key}", { params: { path: { key } }, body: { key, isEnabled, rollout, rules } })),
    onSettled: () => {
      client.invalidateQueries({ queryKey: keys.features });
      // Waiting here keeps the switch where you put it until the fresh list is in.
      return client.invalidateQueries({ queryKey: flagsKey });
    },
  });
}

function Rules({ flag, onDone }: { flag: FlagDetails; onDone: () => void }) {
  const save = useSaveFlag();
  const { data: lookups } = useLookups();
  const { data: staff = [] } = useStaff();
  const [rollout, setRollout] = useState(String(flag.rollout));
  const [rules, setRules] = useState(() => flag.rules.map((r, i) => ({ ...r, key: i })));
  const choices: Record<FlagAttribute, { value: string; label: string }[]> = {
    Role: plain(["Admin", "Manager", "Agent", "Customer"]),
    User: staff.map((s) => ({ value: s.id, label: s.name })),
    Company: (lookups?.companies ?? []).map((c) => ({ value: c.id, label: c.name })),
    Environment: plain(["Development", "Staging", "Production"]),
  };
  const change = (key: number, next: Partial<(typeof rules)[number]>) => setRules((all) => all.map((r) => (r.key === key ? { ...r, ...next } : r)));
  return (
    <form className="mt-4 grid grid-cols-[minmax(0,1fr)] gap-4 rounded-xl bg-muted/60 p-4" onSubmit={(e) => {
      e.preventDefault();
      save.mutate({ ...flag, rollout: toPercent(rollout), rules: rules.map(({ attribute, values, rollout: r }) => ({ attribute, values, rollout: r })) }, { onSuccess: onDone });
    }}>
      <FormError>{save.isError && errorText(save.error)}</FormError>
      {rules.map((r, i) => (
        <div key={r.key} className="grid grid-cols-[minmax(0,1fr)_auto] items-start gap-2 md:grid-cols-[140px_minmax(0,1fr)_110px_auto]">
          <Select aria-label={`Rule ${i + 1}: who`} className="max-w-none [&_button]:h-9" value={r.attribute} onValueChange={(v) => change(r.key, { attribute: v as FlagAttribute, values: [] })} options={attributes} />
          <div className="max-md:order-last max-md:col-span-2"><MultiSelect key={r.attribute} aria-label={`Rule ${i + 1}: values`} placeholder="Any of these" options={[...choices[r.attribute], ...plain(r.values.filter((v) => !choices[r.attribute].some((o) => o.value === v)))]} value={r.values} onValueChange={(values) => change(r.key, { values })} /></div>
          <Input aria-label={`Rule ${i + 1}: share`} type="number" min={0} max={100} endIcon="%" className="max-md:order-last max-md:col-span-2 [&>div]:h-9" value={r.rollout} onChange={(e) => change(r.key, { rollout: toPercent(e.target.value) })} />
          <Button variant="ghost" size="icon" aria-label={`Remove rule ${i + 1}`} onClick={() => setRules((all) => all.filter((x) => x.key !== r.key))}><IconX /></Button>
        </div>
      ))}
      <div className="flex flex-wrap items-center gap-3 text-[13px]">
        <label htmlFor={`rest-${flag.key}`}>{rules.length ? "Everyone else" : "Share of people"}</label>
        <Input id={`rest-${flag.key}`} type="number" min={0} max={100} endIcon="%" className="w-28 [&>div]:h-9" value={rollout} onChange={(e) => setRollout(e.target.value)} />
        <Button variant="outline" size="sm" startIcon={<IconPlus />} disabled={rules.length >= 20} onClick={() => setRules((all) => [...all, { key: Math.max(-1, ...all.map((x) => x.key)) + 1, attribute: "Role", values: [], rollout: 100 }])}>Add a rule</Button>
      </div>
      <div className="flex justify-end gap-2"><Button variant="outline" size="sm" onClick={onDone}>Cancel</Button><Button size="sm" type="submit" loading={save.isPending}>Save</Button></div>
    </form>
  );
}

export function FlagsSection() {
  const { toast } = useToast();
  const flags = useQuery({ queryKey: flagsKey, queryFn: () => get(api.GET("/api/v1/admin/flags")) });
  const save = useSaveFlag();
  const [open, setOpen] = useState<string | null>(null);
  return (
    <Panel title="Feature flags">
      <p className="mb-2 text-[13px] text-muted-foreground">Switch parts of the app on or off. It can take up to 30 seconds to reach everyone.</p>
      {flags.isError ? <LoadError error={flags.error} retry={() => flags.refetch()} /> : flags.isPending ? <Loading /> : (
        <ul className="divide-y divide-border">
          {flags.data.map((flag) => (
            <li key={flag.key} className="py-4">
              <div className="flex items-start gap-4">
                <Switch className="mt-0.5" checked={save.isPending && save.variables.key === flag.key ? save.variables.isEnabled : flag.isEnabled} disabled={save.isPending} aria-label={`${flag.name} is on`}
                  onCheckedChange={(isEnabled) => save.mutate({ ...flag, isEnabled }, { onError: (error) => toast({ title: "Couldn't change it", description: errorText(error), variant: "error" }) })} />
                <div className="min-w-0 flex-1">
                  <h3 className="text-sm font-medium">{flag.name}</h3>
                  <p className="text-[13px] text-muted-foreground">{flag.description}</p>
                  <p className="mt-1 text-xs text-muted-foreground">
                    <code className="font-mono">{flag.key}</code>
                    {flag.isEnabled && ` · ${flag.rules.length ? `${flag.rules.length} ${flag.rules.length === 1 ? "rule" : "rules"}, then ` : ""}${flag.rollout}% of ${flag.rules.length ? "everyone else" : "people"}`}
                    {flag.updatedAtUtc && ` · Changed ${formatDateTime(flag.updatedAtUtc)}`}
                  </p>
                </div>
                <Button size="sm" variant="outline" aria-expanded={open === flag.key} aria-label={`Who gets ${flag.name}`} onClick={() => setOpen(open === flag.key ? null : flag.key)}>Who gets it</Button>
              </div>
              {open === flag.key && <Rules key={flag.updatedAtUtc} flag={flag} onDone={() => setOpen(null)} />}
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}
