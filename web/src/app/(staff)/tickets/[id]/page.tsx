import type { Metadata } from "next";
import { TicketScreen } from "./ticket-screen";

export const metadata: Metadata = { title: "Ticket" };

export default async function TicketPage({ params }: PageProps<"/tickets/[id]">) {
  return <TicketScreen id={(await params).id} />;
}
