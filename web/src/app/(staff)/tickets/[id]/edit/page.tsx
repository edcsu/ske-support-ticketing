import type { Metadata } from "next";
import { EditTicket } from "./edit-ticket";

export const metadata: Metadata = { title: "Edit ticket" };

export default async function EditTicketPage({ params }: PageProps<"/tickets/[id]/edit">) {
  return <EditTicket id={(await params).id} />;
}
