import { ActionIcon, Button, Textarea, TextInput } from "@mantine/core";
import { IconCheck, IconX } from "@tabler/icons-react";
import { useState, type KeyboardEvent, type ReactNode } from "react";
import { ConflictNote } from "./ConflictNote";

export type InlineEditConflict = {
  message: ReactNode;
  savedLabel: string;
};

type InlineEditProps = {
  value: string;
  revision: number;
  label: string;
  maxLength: number;
  onSave: (value: string, expectedRevision: number) => Promise<boolean>;
  onCancel?: () => void;
  conflict?: InlineEditConflict | null;
  multiline?: boolean;
  inputClassName?: string;
  children: ReactNode;
};

export function InlineEdit({
  value,
  revision,
  label,
  maxLength,
  onSave,
  onCancel,
  conflict,
  multiline = false,
  inputClassName,
  children,
}: InlineEditProps) {
  const [draft, setDraft] = useState<string | null>(null);
  const [draftRevision, setDraftRevision] = useState(revision);
  const [error, setError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  const startEditing = () => {
    setDraft(value);
    setDraftRevision(revision);
    setError(null);
  };

  const close = () => {
    setDraft(null);
    setError(null);
  };

  const cancel = () => {
    close();
    onCancel?.();
  };

  const save = async () => {
    const trimmed = (draft ?? "").trim();
    if (!trimmed) {
      setError(`${label} is required.`);
      return;
    }
    if (trimmed === value) {
      cancel();
      return;
    }

    setIsSaving(true);
    const saved = await onSave(trimmed, conflict ? revision : draftRevision);
    setIsSaving(false);
    if (saved) {
      close();
    }
  };

  const handleKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Escape") {
      event.preventDefault();
      cancel();
    }
    if (event.key === "Enter" && (!multiline || event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      save();
    }
  };

  if (draft === null) {
    return (
      <div
        role="button"
        tabIndex={0}
        aria-label={`Edit ${label.toLowerCase()}`}
        onClick={startEditing}
        onKeyDown={(event) => event.key === "Enter" && startEditing()}
        className="-mx-2 cursor-text rounded px-2 py-1 transition-colors hover:bg-[#eff2f1] focus-visible:outline-2 focus-visible:outline-petrol"
      >
        {children}
      </div>
    );
  }

  const inputProps = {
    value: draft,
    onChange: (event: { currentTarget: { value: string } }) => {
      setDraft(event.currentTarget.value);
      setError(null);
    },
    onKeyDown: handleKeyDown,
    error,
    maxLength,
    autoFocus: true,
    disabled: isSaving,
    "aria-label": label,
    classNames: { input: inputClassName },
  };

  const conflictNote = conflict && (
    <div className="mb-2">
      <ConflictNote
        message={conflict.message}
        actions={[
          { label: "Save my version", onClick: save, primary: true },
          { label: "Discard my text", onClick: cancel },
        ]}
      />
    </div>
  );

  const savedVersion = conflict && (
    <div className="mt-3 max-w-[70ch] rounded-lg border border-line bg-panel-2 px-3 py-2.5">
      <span className="mb-1 block text-[11.5px] text-text-3">{conflict.savedLabel}</span>
      <p className="m-0 text-[13px] leading-relaxed whitespace-pre-wrap text-text-2">{value}</p>
    </div>
  );

  if (multiline) {
    return (
      <div className="max-w-[70ch]">
        {conflictNote}
        <Textarea {...inputProps} autosize minRows={4} maxRows={16} />
        {!conflict && (
          <div className="mt-2 flex items-center gap-2">
            <Button size="xs" color="#0f717d" onClick={save} loading={isSaving}>
              Save
            </Button>
            <Button size="xs" variant="default" onClick={cancel} disabled={isSaving}>
              Cancel
            </Button>
            <span className="text-[11.5px] text-text-3">Ctrl+Enter to save, Esc to cancel</span>
          </div>
        )}
        {savedVersion}
      </div>
    );
  }

  return (
    <div className="-mx-2">
      {conflictNote}
      <TextInput {...inputProps} />
      {!conflict && (
        <div className="mt-1.5 flex justify-end gap-1.5">
          <ActionIcon variant="filled" color="#0f717d" size="md" aria-label="Save" onClick={save} loading={isSaving}>
            <IconCheck size={16} />
          </ActionIcon>
          <ActionIcon variant="default" size="md" aria-label="Cancel" onClick={cancel} disabled={isSaving}>
            <IconX size={16} />
          </ActionIcon>
        </div>
      )}
      {savedVersion}
    </div>
  );
}
