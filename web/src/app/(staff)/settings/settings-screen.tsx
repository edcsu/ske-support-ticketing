"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { FormError, Field, Loading, LoadError, Page, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Input } from "@/components/glint/input";
import { useToast } from "@/components/glint/toast";
import { PageHeader } from "@/components/overtrue/page-header";
import { api, errorText, get } from "@/lib/api";
import { keys, useFeature, useMe } from "@/lib/queries";
import type { AlertKind, Me } from "@/lib/types";

const alertKinds: { kind: AlertKind; label: string; description: string }[] = [
  { kind: "Assigned", label: "A ticket is given to me", description: "When someone else assigns you a ticket." },
  { kind: "Mentioned", label: "Someone mentions me", description: "In an internal note." },
  { kind: "Replied", label: "A customer replies", description: "On your tickets and ones you watch." },
  { kind: "Due", label: "A ticket is due soon or overdue", description: "On your tickets." },
  { kind: "Other", label: "Everything else", description: "Such as alerts from automation rules." },
];

export function ProfileForm({ me }: { me: Me }) {
  const client = useQueryClient();
  const { toast } = useToast();
  const [name, setName] = useState(me.name);
  const [currentPassword, setCurrent] = useState("");
  const [newPassword, setNew] = useState("");
  const save = useMutation({
    mutationFn: () => get(api.PUT("/api/auth/me", { body: { name: name.trim(), currentPassword: currentPassword || null, newPassword: newPassword || null } })),
    onSuccess: (next) => {
      client.setQueryData(keys.me, next);
      client.invalidateQueries({ queryKey: keys.staff });
      setCurrent("");
      setNew("");
      toast({ title: "Saved", variant: "success" });
    },
  });
  return (
    <Panel title="You">
      <form className="grid max-w-md gap-5" onSubmit={(e) => { e.preventDefault(); save.mutate(); }}>
        <FormError>{save.isError && errorText(save.error)}</FormError>
        <Field label="Name" required>{(id) => <Input id={id} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" maxLength={120} required />}</Field>
        <Field label="Email" hint="Ask an admin to change this.">{(id) => <Input id={id} value={me.email} disabled />}</Field>
        <fieldset className="grid gap-4 border-t border-border pt-5">
          <legend className="sr-only">Change your password</legend>
          <Field label="Current password" optional hint="Only if you want a new one.">{(id) => <Input id={id} type="password" autoComplete="current-password" value={currentPassword} onChange={(e) => setCurrent(e.target.value)} required={!!newPassword} />}</Field>
          <Field label="New password" optional hint="At least 10 characters.">{(id) => <Input id={id} type="password" autoComplete="new-password" value={newPassword} onChange={(e) => setNew(e.target.value)} minLength={10} required={!!currentPassword} />}</Field>
        </fieldset>
        <Button type="submit" className="justify-self-start" loading={save.isPending}>Save</Button>
      </form>
    </Panel>
  );
}

function EmailChoices() {
  const client = useQueryClient();
  const { toast } = useToast();
  const key = [...keys.alerts, "email"];
  const choices = useQuery({ queryKey: key, queryFn: () => get(api.GET("/api/notifications/email-choices")) });
  const save = useMutation({
    mutationFn: (kinds: AlertKind[]) => get(api.PUT("/api/notifications/email-choices", { body: { kinds } })),
    onMutate: (kinds) => client.setQueryData(key, kinds),
    onError: (error) => toast({ title: "Couldn't save", description: errorText(error), variant: "error" }),
    onSettled: () => client.invalidateQueries({ queryKey: key }),
  });
  const hasEmail = useFeature("email");
  const chosen = choices.data ?? [];
  return (
    <Panel title="Email me when">
      {choices.isError ? <LoadError error={choices.error} retry={() => choices.refetch()} /> : choices.isPending ? <Loading rows={4} /> : (
        <div className="grid gap-4">
          {hasEmail === false && <p className="rounded-xl bg-muted px-3 py-2.5 text-[13px] text-muted-foreground">Email is switched off right now. Your choices are kept for when it&apos;s back on.</p>}
          {alertKinds.map(({ kind, label, description }) => (
            <Checkbox key={kind} label={label} description={description} checked={chosen.includes(kind)}
              onChange={(e) => save.mutate(e.target.checked ? [...chosen, kind] : chosen.filter((k) => k !== kind))} />
          ))}
          <p className="text-xs text-muted-foreground">You always get these in the bell at the top.</p>
        </div>
      )}
    </Panel>
  );
}

export function SettingsScreen() {
  const { data: me } = useMe();
  return (
    <Page className="max-w-5xl">
      <PageHeader title="Settings" description="Your profile and what you hear about." />
      <div className="grid items-start gap-4 lg:grid-cols-2">
        {me && <ProfileForm me={me} />}
        <EmailChoices />
      </div>
    </Page>
  );
}
