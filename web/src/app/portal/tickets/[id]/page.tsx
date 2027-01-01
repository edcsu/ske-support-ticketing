import type { Metadata } from "next";
import { PortalTicketScreen } from "./portal-ticket";

export const metadata: Metadata = { title: "Ticket" };

export default async function PortalTicketPage({ params }: PageProps<"/portal/tickets/[id]">) {
  return <PortalTicketScreen id={(await params).id} />;
}
