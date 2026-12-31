"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { zodResolver } from "@hookform/resolvers/zod";
import { Controller, useForm, type Path } from "react-hook-form";
import { z } from "zod";
import { Field, FormError, Panel, Textarea } from "@/components/app/bits";
import { fileTypes, maxFileSize, uploadFile } from "@/components/app/upload";
import { Button, buttonVariants } from "@/components/glint/button";
import { Input } from "@/components/glint/input";
import { Select } from "@/components/glint/select";
import { useToast } from "@/components/glint/toast";
import { FileUpload, type FileUploadItem } from "@/components/overtrue/file-upload";
import { MultiSelect } from "@/components/overtrue/multi-select";
import { api, ApiError, errorText, get } from "@/lib/api";
import { useLookups, useRefreshTickets, useStaff, useTeams } from "@/lib/queries";
import { channels, priorities, type TicketDetails } from "@/lib/types";
import { CustomerPicker } from "./customer-picker";

const nobody = "none";

const schema = z.object({
  subject: z.string().trim().min(1, "Give it a short subject.").max(200, "Keep it under 200 characters."),
  description: z.string().trim().min(1, "Say what's going on.").max(20_000, "That's too long."),
  customer: z.custom<{ id: string; name: string; company: string | null }>((v) => !!v, "Pick a customer."),
  categoryId: z.string().min(1, "Pick a category."),
  priority: z.enum(["Urgent", "High", "Medium", "Low"]),
  channel: z.enum(["Email", "Chat", "Phone", "Web"]),
  assigneeId: z.string(),
  teamId: z.string(),
  tags: z.array(z.string()),
});
type Values = z.infer<typeof schema>;

/** Used for both new tickets and edits. */
export function TicketForm({ ticket }: { ticket?: TicketDetails }) {
  const router = useRouter();
  const refresh = useRefreshTickets();
  const { toast } = useToast();
  const { data: lookups } = useLookups();
  const { data: staff = [] } = useStaff();
  const { data: teams = [] } = useTeams();
  const [files, setFiles] = useState<FileUploadItem[]>([]);
  const [problem, setProblem] = useState("");

  const { register, control, handleSubmit, setError, formState: { errors, isSubmitting } } = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: ticket
      ? { ...ticket, customer: { ...ticket.customer }, assigneeId: ticket.assigneeId ?? nobody, teamId: ticket.teamId ?? nobody }
      : { subject: "", description: "", categoryId: "", priority: "Medium", channel: "Phone", assigneeId: nobody, teamId: nobody, tags: [] },
  });

  const save = async ({ customer, ...values }: Values) => {
    setProblem("");
    const body = {
      ...values,
      customerId: customer.id,
      assigneeId: values.assigneeId === nobody ? null : values.assigneeId,
      teamId: values.teamId === nobody ? null : values.teamId,
    };
    try {
      if (ticket) {
        await get(api.PUT("/api/v1/tickets/{id}", { params: { path: { id: ticket.id } }, body: { ...body, id: ticket.id, version: ticket.version } }));
        await refresh();
        router.push(`/tickets/${ticket.id}`);
        return;
      }
      const made = await get(api.POST("/api/v1/tickets", { body }));
      // The ticket is saved by now, so a file that fails shouldn't lose it.
      const sent = await Promise.allSettled(files.filter((f) => f.file).map((f) => uploadFile(made.id, f.file!, false)));
      const failed = sent.filter((r) => r.status === "rejected").length;
      toast(failed
        ? { title: `Ticket ${made.number} created`, description: `${failed} ${failed === 1 ? "file" : "files"} didn't upload. Try again on the ticket.`, variant: "warning", duration: 8000 }
        : { title: `Ticket ${made.number} created`, variant: "success" });
      await refresh();
      router.push(`/tickets/${made.id}`);
    } catch (error) {
      if (error instanceof ApiError) {
        for (const [field, messages] of Object.entries(error.fields)) {
          const name = field === "customerId" ? "customer" : field;
          if (name in schema.shape) setError(name as Path<Values>, { message: messages[0] });
        }
      }
      setProblem(errorText(error));
    }
  };

  const wide = "max-w-none";
  // Keep an old category in the list while editing, even if it's switched off now.
  const categories = (lookups?.categories ?? []).filter((c) => c.isActive || c.id === ticket?.categoryId);
  const people = staff.filter((s) => s.isActive || s.id === ticket?.assigneeId);

  return (
    <form noValidate onSubmit={handleSubmit(save)} className="grid grid-cols-[minmax(0,1fr)] items-start gap-4 lg:grid-cols-[minmax(0,1fr)_340px]">
      <Panel className="grid grid-cols-[minmax(0,1fr)] gap-5">
        <FormError>{problem}</FormError>
        <Field label="Subject" required>
          {(id) => <Input id={id} {...register("subject")} error={errors.subject?.message} placeholder="Can't sign in after the update" maxLength={200} />}
        </Field>
        <Field label="Customer" required error={errors.customer?.message as string | undefined}>
          {(id) => (
            <Controller control={control} name="customer" render={({ field }) => (
              <CustomerPicker id={id} value={field.value ?? null} onChange={field.onChange} invalid={!!errors.customer} />
            )} />
          )}
        </Field>
        <Field label="What's going on?" required error={errors.description?.message}>
          {(id) => <Textarea id={id} {...register("description")} aria-invalid={!!errors.description} className="min-h-44" />}
        </Field>
        {!ticket && (
          <Field label="Files" optional>
            {() => <FileUpload files={files} onFilesChange={setFiles} accept={fileTypes} maxSize={maxFileSize} maxFiles={10} locale="en-GB" hint="PDF, images, Office, text, CSV or ZIP, up to 10 MB each" />}
          </Field>
        )}
      </Panel>
      <div className="grid gap-4">
        <Panel className="grid gap-4">
          <Field label="Category" required error={errors.categoryId?.message}>
            {(id) => <Controller control={control} name="categoryId" render={({ field }) => (
              <Select id={id} className={wide} value={field.value} onValueChange={field.onChange} placeholder="Pick one" options={categories.map((c) => ({ value: c.id, label: c.name }))} />
            )} />}
          </Field>
          <Field label="Priority" hint="Sets how long you have to resolve it.">
            {(id) => <Controller control={control} name="priority" render={({ field }) => (
              <Select id={id} className={wide} value={field.value} onValueChange={field.onChange} options={priorities.map((p) => ({ value: p, label: p }))} />
            )} />}
          </Field>
          <Field label="Channel">
            {(id) => <Controller control={control} name="channel" render={({ field }) => (
              <Select id={id} className={wide} value={field.value} onValueChange={field.onChange} options={channels.map((c) => ({ value: c, label: c }))} />
            )} />}
          </Field>
          <Field label="Assignee" optional>
            {(id) => <Controller control={control} name="assigneeId" render={({ field }) => (
              <Select id={id} className={wide} value={field.value} onValueChange={field.onChange} options={[{ value: nobody, label: "Unassigned" }, ...people.map((s) => ({ value: s.id, label: s.name }))]} />
            )} />}
          </Field>
          <Field label="Team" optional>
            {(id) => <Controller control={control} name="teamId" render={({ field }) => (
              <Select id={id} className={wide} value={field.value} onValueChange={field.onChange} options={[{ value: nobody, label: "No team" }, ...teams.map((t) => ({ value: t.id, label: t.name }))]} />
            )} />}
          </Field>
          <Field label="Tags" optional>
            {() => <Controller control={control} name="tags" render={({ field }) => (
              <MultiSelect aria-label="Tags" creatable placeholder="Add a tag" value={field.value} onValueChange={(v) => field.onChange(v)}
                options={[...new Set([...(lookups?.tags ?? []), ...field.value])].map((t) => ({ value: t, label: t }))} />
            )} />}
          </Field>
        </Panel>
        <div className="flex justify-end gap-2">
          <Link href={ticket ? `/tickets/${ticket.id}` : "/tickets"} className={buttonVariants({ variant: "outline" })}>Cancel</Link>
          <Button type="submit" loading={isSubmitting}>{ticket ? "Save changes" : "Create ticket"}</Button>
        </div>
      </div>
    </form>
  );
}
