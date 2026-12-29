import type { Metadata } from "next";
import { Page } from "@/components/app/bits";
import { PageHeader } from "@/components/overtrue/page-header";
import { TicketForm } from "@/components/tickets/ticket-form";

export const metadata: Metadata = { title: "New ticket" };

export default function NewTicketPage() {
  return (
    <Page className="max-w-6xl">
      <PageHeader title="New ticket" description="Log something a customer told you about." />
      <TicketForm />
    </Page>
  );
}
