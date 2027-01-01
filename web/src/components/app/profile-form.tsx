"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Field, FormError, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Input } from "@/components/glint/input";
import { useToast } from "@/components/glint/toast";
import { api, errorText, get } from "@/lib/api";
import { keys } from "@/lib/queries";
import type { Me } from "@/lib/types";

/** Your name and password. Used by staff and customers. */
export function ProfileForm({ me }: { me: Me }) {
  const client = useQueryClient();
  const { toast } = useToast();
  const [name, setName] = useState(me.name);
  const [currentPassword, setCurrent] = useState("");
  const [newPassword, setNew] = useState("");
  const save = useMutation({
    mutationFn: () => get(api.PUT("/api/v1/auth/me", { body: { name: name.trim(), currentPassword: currentPassword || null, newPassword: newPassword || null } })),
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
        <Field label="Email" hint={me.role === "Customer" ? "Ask us if this needs to change." : "Ask an admin to change this."}>{(id) => <Input id={id} value={me.email} disabled />}</Field>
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

