"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { IconDownload, IconFile, IconFileTypePdf, IconFileZip, IconLock, IconPhoto, IconTrash } from "@tabler/icons-react";
import { fileTypes, maxFileSize, uploadFile } from "@/components/app/upload";
import { LoadError, Loading, Panel } from "@/components/app/bits";
import { Button } from "@/components/glint/button";
import { Checkbox } from "@/components/glint/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { useToast } from "@/components/glint/toast";
import { FileList } from "@/components/overtrue/file-list";
import { FileUpload, type FileUploadItem } from "@/components/overtrue/file-upload";
import { api, errorText, get } from "@/lib/api";
import { download } from "@/lib/download";
import { formatDateTime, formatSize } from "@/lib/format";
import { keys, useDocuments } from "@/lib/queries";
import type { DocumentInfo } from "@/lib/types";

function iconFor(type: string) {
  if (type.startsWith("image/")) return <IconPhoto />;
  if (type === "application/pdf") return <IconFileTypePdf />;
  if (type === "application/zip") return <IconFileZip />;
  return <IconFile />;
}

/** The files on a ticket: add, download and delete. Used by staff and in the portal. */
export function DocumentsPanel({ ticketId, isStaff, canAdd = true }: { ticketId: string; isStaff: boolean; canAdd?: boolean }) {
  const client = useQueryClient();
  const { toast } = useToast();
  const documents = useDocuments(ticketId);
  const [isInternal, setInternal] = useState(false);
  const [uploads, setUploads] = useState<FileUploadItem[]>([]);
  const [deleting, setDeleting] = useState<DocumentInfo | null>(null);
  const refresh = () => client.invalidateQueries({ queryKey: keys.documents(ticketId) });

  const remove = useMutation({
    mutationFn: (id: string) => get(api.DELETE("/api/v1/documents/{id}", { params: { path: { id } } })),
    onSuccess: () => {
      setDeleting(null);
      toast({ title: "File deleted", variant: "success" });
    },
    onSettled: refresh,
  });
  const save = (doc: DocumentInfo) =>
    download(`/api/v1/documents/${doc.id}/download`, doc.fileName).catch((error) =>
      toast({ title: "Couldn't download", description: errorText(error), variant: "error" }),
    );

  return (
    <Panel title={`Files${documents.data?.length ? ` (${documents.data.length})` : ""}`}>
      <div className="grid grid-cols-[minmax(0,1fr)] gap-3">
        {documents.isError ? (
          <LoadError error={documents.error} retry={() => documents.refetch()} />
        ) : documents.isPending ? (
          <Loading rows={2} />
        ) : (
          <FileList
            emptyMessage="No files yet."
            items={documents.data.map((d) => ({
              id: d.id,
              name: d.fileName,
              description: `${formatSize(d.size)} · ${d.uploadedBy} · ${formatDateTime(d.createdAtUtc)}${d.isInternal ? " · Staff only" : ""}`,
              icon: d.isInternal ? <IconLock /> : iconFor(d.contentType),
              actions: (
                <span className="flex">
                  <Button variant="ghost" size="icon" className="size-8" aria-label={`Download ${d.fileName}`} onClick={() => save(d)}>
                    <IconDownload />
                  </Button>
                  {d.canDelete && (
                    <Button variant="ghost" size="icon" className="size-8" aria-label={`Delete ${d.fileName}`} onClick={() => { remove.reset(); setDeleting(d); }}>
                      <IconTrash />
                    </Button>
                  )}
                </span>
              ),
            }))}
          />
        )}
        {canAdd && (
          <>
            {isStaff && <Checkbox label="Staff only" checked={isInternal} onChange={(e) => setInternal(e.target.checked)} />}
            <FileUpload
              variant="compact"
              files={uploads}
              // Once a file is up it shows in the list above, so take it off this one.
              onFilesChange={(items) => setUploads(items.filter((i) => i.status !== "done"))}
              upload={(file, context) => uploadFile(ticketId, file, isInternal, context)}
              onUploadComplete={refresh}
              accept={fileTypes}
              maxSize={maxFileSize}
              locale="en-GB"
              hint="PDF, images, Office, text, CSV or ZIP, up to 10 MB"
            />
          </>
        )}
      </div>
      <Dialog open={!!deleting} onOpenChange={(open) => !open && setDeleting(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Delete this file?</DialogTitle>
            <DialogDescription>{deleting?.fileName} will be gone for good.</DialogDescription>
          </DialogHeader>
          {remove.isError && <p role="alert" className="mt-3 text-sm text-destructive">{errorText(remove.error)}</p>}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDeleting(null)}>Keep it</Button>
            <Button variant="destructive" loading={remove.isPending} onClick={() => deleting && remove.mutate(deleting.id)}>Delete</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </Panel>
  );
}
