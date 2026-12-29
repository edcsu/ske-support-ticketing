"use client";

import { ProfileForm } from "@/components/app/profile-form";
import { Page } from "@/components/app/bits";
import { PageHeader } from "@/components/overtrue/page-header";
import { useMe } from "@/lib/queries";

export function AccountScreen() {
  const { data: me } = useMe();
  return <Page className="max-w-2xl"><PageHeader title="Your account" />{me && <ProfileForm me={me} />}</Page>;
}
