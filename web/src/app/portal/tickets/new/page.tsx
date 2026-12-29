import type { Metadata } from "next";
import { NewPortalTicket } from "./new-ticket";

export const metadata: Metadata = { title: "New ticket" };

export default function Page() {
  return <NewPortalTicket />;
}
