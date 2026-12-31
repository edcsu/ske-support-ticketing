"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ProfileForm } from "@/components/app/profile-form";
import { Loading, LoadError, Page, Panel } from "@/components/app/bits";
import { Checkbox } from "@/components/glint/checkbox";
import { useToast } from "@/components/glint/toast";
import { PageHeader } from "@/components/overtrue/page-header";
import { api, errorText, get } from "@/lib/api";
import { keys, useFeature, useMe } from "@/lib/queries";
import type { AlertKind } from "@/lib/types";

const alertKinds: { kind: AlertKind; label: string; description: string }[] = [
  { kind: "Assigned", label: "A ticket is given to me", description: "When someone else assigns you a ticket." },
  { kind: "Mentioned", label: "Someone mentions me", description: "In an internal note." },
  { kind: "Replied", label: "A customer replies", description: "On your tickets and ones you watch." },
  { kind: "Due", label: "A ticket is due soon or overdue", description: "On your tickets." },
  { kind: "Other", label: "Everything else", description: "Such as alerts from automation rules." },
];

function EmailChoices() {
  const client = useQueryClient();
  const { toast } = useToast();
  const key = [...keys.alerts, "email"];
  const choices = useQuery({ queryKey: key, queryFn: () => get(api.GET("/api/v1/notifications/email-choices")) });
  const save = useMutation({
    mutationFn: (kinds: AlertKind[]) => get(api.PUT("/api/v1/notifications/email-choices", { body: { kinds } })),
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
