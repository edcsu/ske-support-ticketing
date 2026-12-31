"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { IconPlus, IconX } from "@tabler/icons-react";
import { Field, FormError, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { useToast } from "@/components/glint/toast";
import { MultiSelect } from "@/components/overtrue/multi-select";
import { api, errorText, get } from "@/lib/api";
import { keys, useLookups, useStaff, useTeams } from "@/lib/queries";
import { channels, priorities, statuses, type RuleField, type RuleInfo, type RuleTrigger, type TicketPriority } from "@/lib/types";
import { fieldLabels, triggerLabels } from "./rule-text";

const none = "none";
const auto = "auto";
const plain = (values: string[]) => values.map((v) => ({ value: v, label: v }));

export function RuleEditor({ rule, nextPosition, onDone }: { rule: RuleInfo | null; nextPosition: number; onDone: () => void }) {
  const client = useQueryClient();
  const { toast } = useToast();
  const { data: staff = [] } = useStaff();
  const { data: teams = [] } = useTeams();
  const { data: lookups } = useLookups();
  const [name, setName] = useState(rule?.name ?? "");
  const [trigger, setTrigger] = useState<RuleTrigger>(rule?.trigger ?? "Created");
  const [conditions, setConditions] = useState(() => (rule?.conditions ?? []).map((c, i) => ({ ...c, key: i })));
  const [actions, setActions] = useState<RuleInfo["actions"]>(
    rule?.actions ?? { assignTo: null, autoAssign: false, setTeam: null, setPriority: null, addTags: [], notifyAssignee: false, notifyPeople: [] },
  );
  const act = (change: Partial<RuleInfo["actions"]>) => setActions((a) => ({ ...a, ...change }));
  const people = staff.filter((s) => s.isActive).map((s) => ({ value: s.id, label: s.name }));
  const teamOptions = teams.map((t) => ({ value: t.id, label: t.name }));
  const tags = lookups?.tags ?? [];

  const choices: Record<RuleField, { value: string; label: string }[]> = {
    Priority: plain(priorities),
    Status: plain(statuses),
    Channel: plain(channels),
    Category: (lookups?.categories ?? []).map((c) => ({ value: c.id, label: c.name })),
    Company: (lookups?.companies ?? []).map((c) => ({ value: c.id, label: c.name })),
    Team: teamOptions,
    Tag: plain(tags),
    SubjectContains: [],
  };

  const save = useMutation({
    mutationFn: () => {
      const body = {
        id: rule?.id ?? null, name: name.trim(), isEnabled: rule?.isEnabled ?? true, trigger, position: rule?.position ?? nextPosition,
        conditions: conditions.map(({ field, values }) => ({ field, values })),
        actions,
      };
      return rule ? get(api.PUT("/api/v1/rules/{id}", { params: { path: { id: rule.id } }, body })) : get(api.POST("/api/v1/rules", { body }));
    },
    onSuccess: () => {
      toast({ title: "Rule saved", variant: "success" });
      client.invalidateQueries({ queryKey: keys.rules });
      onDone();
    },
  });

  const change = (key: number, next: Partial<(typeof conditions)[number]>) =>
    setConditions((all) => all.map((c) => (c.key === key ? { ...c, ...next } : c)));

  return (
    <Panel title={rule ? "Edit rule" : "New rule"}>
      <form className="grid grid-cols-[minmax(0,1fr)] gap-6" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <FormError>{save.isError && errorText(save.error)}</FormError>
        <Field label="Name" required className="max-w-md">{(id) => <Input id={id} value={name} onChange={(e) => setName(e.target.value)} placeholder="Urgent goes to Billing" maxLength={100} required autoFocus />}</Field>
        <Field label="When" className="max-w-md">{(id) => (
          <Select id={id} className="max-w-none" value={trigger} onValueChange={(v) => setTrigger(v as RuleTrigger)} options={Object.entries(triggerLabels).map(([value, label]) => ({ value, label }))} />
        )}</Field>

        <fieldset className="grid grid-cols-[minmax(0,1fr)] gap-3">
          <legend className="mb-2 text-sm font-medium">Only if <span className="font-normal text-muted-foreground">(all of these are true)</span></legend>
          {conditions.length === 0 && <p className="text-[13px] text-muted-foreground">No conditions, so it runs every time.</p>}
          {conditions.map((c) => (
            <div key={c.key} className="grid grid-cols-[minmax(0,1fr)_auto] items-start gap-2 sm:grid-cols-[200px_minmax(0,1fr)_auto]">
              <Select aria-label="What to check" className="max-w-none [&_button]:h-9" value={c.field} onValueChange={(v) => change(c.key, { field: v as RuleField, values: [] })}
                options={Object.entries(fieldLabels).map(([value, label]) => ({ value, label }))} />
              <div className="max-sm:order-last max-sm:col-span-2">
                <MultiSelect
                  // A new field needs a clean start.
                  key={c.field}
                  aria-label={fieldLabels[c.field]}
                  creatable={c.field === "SubjectContains" || c.field === "Tag"}
                  placeholder={c.field === "SubjectContains" ? "Type a word and press Enter" : "Any of these"}
                  options={[...choices[c.field], ...plain(c.values.filter((v) => !choices[c.field].some((o) => o.value === v)))]}
                  value={c.values}
                  onValueChange={(values) => change(c.key, { values })}
                />
              </div>
              <Button variant="ghost" size="icon" aria-label="Remove this condition" onClick={() => setConditions((all) => all.filter((x) => x.key !== c.key))}><IconX /></Button>
            </div>
          ))}
          <Button variant="outline" size="sm" className="justify-self-start" startIcon={<IconPlus />} disabled={conditions.length >= 10}
            onClick={() => setConditions((all) => [...all, { key: Math.max(-1, ...all.map((c) => c.key)) + 1, field: "Priority", values: [] }])}>Add a condition</Button>
        </fieldset>

        <fieldset className="grid gap-4 sm:grid-cols-2">
          <legend className="mb-2 text-sm font-medium">Then</legend>
          <Field label="Assign to">{(id) => (
            <Select id={id} className="max-w-none" value={actions.autoAssign ? auto : (actions.assignTo ?? none)}
              onValueChange={(v) => act({ autoAssign: v === auto, assignTo: v === auto || v === none ? null : v })}
              options={[{ value: none, label: "Leave as is" }, { value: auto, label: "Someone, automatically" }, ...people]} />
          )}</Field>
          <Field label="Give to team">{(id) => (
            <Select id={id} className="max-w-none" value={actions.setTeam ?? none} onValueChange={(v) => act({ setTeam: v === none ? null : v })} options={[{ value: none, label: "Leave as is" }, ...teamOptions]} />
          )}</Field>
          <Field label="Set priority">{(id) => (
            <Select id={id} className="max-w-none" value={actions.setPriority ?? none} onValueChange={(v) => act({ setPriority: v === none ? null : (v as TicketPriority) })} options={[{ value: none, label: "Leave as is" }, ...plain(priorities)]} />
          )}</Field>
          <Field label="Add tags">{() => (
            <MultiSelect aria-label="Add tags" creatable placeholder="Pick or type a tag" options={plain([...new Set([...tags, ...actions.addTags])])} value={actions.addTags} onValueChange={(addTags) => act({ addTags })} />
          )}</Field>
          <Field label="Tell these people">{() => (
            <MultiSelect aria-label="Tell these people" placeholder="Pick people" options={people} value={actions.notifyPeople} onValueChange={(notifyPeople) => act({ notifyPeople })} />
          )}</Field>
          <div className="self-end pb-2"><Checkbox label="Tell the assignee" checked={actions.notifyAssignee} onChange={(e) => act({ notifyAssignee: e.target.checked })} /></div>
        </fieldset>
        <div className="flex justify-end gap-2 border-t border-border pt-4">
          <Button variant="outline" onClick={onDone}>Cancel</Button>
          <Button type="submit" loading={save.isPending}>Save rule</Button>
        </div>
      </form>
    </Panel>
  );
}
