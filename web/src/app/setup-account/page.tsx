import type { Metadata } from "next";
import { SetupAccount } from "./setup-account";

export const metadata: Metadata = { title: "Set up your account", referrer: "no-referrer" };

export default async function SetupAccountPage({ searchParams }: PageProps<"/setup-account">) {
  const { user, token } = await searchParams;
  return <SetupAccount userId={typeof user === "string" ? user : ""} token={typeof token === "string" ? token : ""} />;
}
