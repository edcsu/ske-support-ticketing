import type { Metadata } from "next";
import { PortalTickets } from "./portal-tickets";

export const metadata: Metadata = { title: "Your tickets" };

export default function Page() {
  return <PortalTickets />;
}
