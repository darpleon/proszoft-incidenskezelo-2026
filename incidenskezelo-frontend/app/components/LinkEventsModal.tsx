import { Button, Modal } from "@mantine/core";
import { isAxiosError } from "axios";
import { useEffect, useState } from "react";
import api from "~/api/api";
import { EventPicker } from "./EventPicker";
import { FormAlert } from "./FormAlert";
import type { ILinkedEventConflict } from "~/interfaces/IConflict";
import type { IEvent } from "~/interfaces/IEvent";

type LinkEventsModalProps = {
  incidentId: string;
  opened: boolean;
  onClose: () => void;
  onLinked: () => Promise<void>;
};

function takenEvents(error: unknown): ILinkedEventConflict[] | null {
  if (isAxiosError(error) && error.response?.status === 409 && Array.isArray(error.response.data?.events)) {
    return error.response.data.events;
  }
  return null;
}

export function LinkEventsModal({ incidentId, opened, onClose, onLinked }: LinkEventsModalProps) {
  const [events, setEvents] = useState<IEvent[]>([]);
  const [loadError, setLoadError] = useState(false);
  const [selectedIds, setSelectedIds] = useState<number[]>([]);
  const [taken, setTaken] = useState<ILinkedEventConflict[]>([]);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);

  useEffect(() => {
    if (!opened) return;

    setSelectedIds([]);
    setTaken([]);
    setSaveError(null);
    api.Event.getLatest()
      .then((response) => {
        setEvents(response.data.filter((event) => event.incidentId === null));
        setLoadError(false);
      })
      .catch(() => setLoadError(true));
  }, [opened]);

  const link = async () => {
    setIsSaving(true);
    setSaveError(null);
    try {
      await api.Incident.linkEvents(incidentId, selectedIds);
      await onLinked();
      onClose();
    } catch (error) {
      const conflicts = takenEvents(error);
      if (conflicts) {
        setTaken((current) => [...current, ...conflicts]);
        setSelectedIds((current) => current.filter((id) => !conflicts.some((conflict) => conflict.eventId === id)));
      } else {
        setSaveError("The events could not be linked. Please try again.");
      }
    }
    setIsSaving(false);
  };

  const count = selectedIds.length;

  return (
    <Modal opened={opened} onClose={onClose} title="Link events" size="lg" centered>
      {saveError && <FormAlert title="Not linked" message={saveError} />}
      <EventPicker
        events={events}
        selectedIds={selectedIds}
        onChange={setSelectedIds}
        loadError={loadError}
        label="Unlinked events"
        taken={taken}
      />
      <div className="mt-4 flex items-center justify-end gap-2">
        {taken.length > 0 && <span className="mr-auto text-[11.5px] text-text-2">Nothing was linked yet. Your other selection is kept.</span>}
        <Button variant="default" onClick={onClose} disabled={isSaving}>
          Cancel
        </Button>
        <Button color="#0f717d" onClick={link} loading={isSaving} disabled={count === 0}>
          Link {count === 0 ? "events" : `${count} event${count === 1 ? "" : "s"}`}
        </Button>
      </div>
    </Modal>
  );
}
