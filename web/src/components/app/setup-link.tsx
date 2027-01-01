"use client";

import { useState } from "react";
import { IconCheck, IconCopy } from "@tabler/icons-react";
import { Button } from "@/components/glint/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/glint/dialog";
import { Input } from "@/components/glint/input";

/** Shows a link someone uses to pick their password. Handy while email is switched off. */
export function SetupLinkDialog({ name, url, onClose }: { name: string; url: string | null; onClose: () => void }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    await navigator.clipboard.writeText(url!);
    setCopied(true);
  };
  return (
    <Dialog open={!!url} onOpenChange={(open) => { if (!open) { setCopied(false); onClose(); } }}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>Set-up link for {name}</DialogTitle>
          <DialogDescription>Send them this link so they can pick a password. Anyone with the link can use it, so only send it to them.</DialogDescription>
        </DialogHeader>
        <Input readOnly aria-label="Set-up link" value={url ?? ""} onFocus={(e) => e.target.select()} className="mt-4" />
        <DialogFooter>
          <Button startIcon={copied ? <IconCheck /> : <IconCopy />} onClick={copy}>{copied ? "Copied" : "Copy link"}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
