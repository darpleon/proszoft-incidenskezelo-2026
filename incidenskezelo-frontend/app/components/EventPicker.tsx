import { Checkbox, TextInput, UnstyledButton } from "@mantine/core";
import { useState, type ReactNode } from "react";
import { ConflictNote } from "./ConflictNote";
import { EmptyState } from "./EmptyState";
import { OptionalLabel } from "./OptionalLabel";
import type { ILinkedEventConflict } from "~/interfaces/IConflict";
import type { IEvent } from "~/interfaces/IEvent";
import { formatDateTime, formatTime } from "~/lib/format";
import { eventTypeLabels, severityLabels, severityTextColors } from "~/lib/labels";

type EventPickerProps = {
  events: IEvent[];
  selectedIds: number[];
  onChange: (selectedIds: number[]) => void;
  loadError?: boolean;
  label?: ReactNode;
  taken?: ILinkedEventConflict[];
};

function matchesSearch(event: IEvent, search: string) {
  const text = search.trim().toLowerCase();
  if (!text) return true;

  return `evt-${event.eventId}`.includes(text) || event.serviceCode.includes(text);
}

function TakenEventNote({ conflict }: { conflict: ILinkedEventConflict }) {
  return (
    <ConflictNote
      message={
        <>
          Not linked. <b className="font-semibold text-text">{conflict.linkedBy ?? "Someone"}</b> linked it to{" "}
          <b className="font-semibold text-text">{conflict.incidentId.slice(0, 8).toUpperCase()}</b>
          {conflict.linkedAtUtc && ` at ${formatTime(conflict.linkedAtUtc)}`}, after you opened this list.
        </>
      }
    />
  );
}

export function EventPicker({
  events,
  selectedIds,
  onChange,
  loadError = false,
  label = <OptionalLabel>Related events</OptionalLabel>,
  taken = [],
}: EventPickerProps) {
  const [search, setSearch] = useState("");
  const visibleEvents = events
    .filter((event) => matchesSearch(event, search))
    .sort((a, b) => b.occurredAtUtc.localeCompare(a.occurredAtUtc));

  const toggle = (eventId: number) => {
    onChange(selectedIds.includes(eventId) ? selectedIds.filter((id) => id !== eventId) : [...selectedIds, eventId]);
  };

  return (
    <div className="flex min-h-0 min-w-0 flex-col">
      <div className="mb-2 flex flex-wrap items-center gap-2.5">
        <span className="text-sm font-medium">{label}</span>
        <TextInput
          value={search}
          onChange={(event) => setSearch(event.currentTarget.value)}
          placeholder="Search by ID or source"
          aria-label="Search events"
          size="xs"
          className="ml-auto w-[200px] max-[680px]:ml-0 max-[680px]:w-full"
        />
      </div>

      <div className="min-h-[220px] flex-1 overflow-y-auto rounded-lg border border-line max-[1080px]:max-h-[460px] max-[1080px]:flex-none">
        <div className="sticky top-0 z-[2] border-b border-[#eff2f1] bg-panel-2 px-3 py-1.5 text-[11.5px] font-semibold text-text-2">
          Not linked to an incident <span className="font-normal text-text-3">{events.length}</span>
        </div>

        {loadError && <EmptyState>The events could not be loaded.</EmptyState>}
        {!loadError && events.length === 0 && <EmptyState>Every event is already linked to an incident.</EmptyState>}
        {events.length > 0 && visibleEvents.length === 0 && <EmptyState>No events match the search.</EmptyState>}

        {visibleEvents.map((event) => {
          const isSelected = selectedIds.includes(event.eventId);
          const takenBy = taken.find((conflict) => conflict.eventId === event.eventId);

          if (takenBy) {
            return (
              <div key={event.eventId} className="flex items-start gap-2.5 border-b border-high-line bg-high-bg px-3 py-2">
                <Checkbox checked={false} disabled size="xs" mt={3} aria-label={`EVT-${event.eventId} is no longer available`} />
                <span className="min-w-0 flex-1">
                  <span className="block text-[13px] text-text-3 line-through">
                    {eventTypeLabels[event.eventType] ?? event.eventType} · EVT-{event.eventId} · {event.serviceCode}
                  </span>
                  <span className="mt-1 block">
                    <TakenEventNote conflict={takenBy} />
                  </span>
                </span>
              </div>
            );
          }

          return (
            <label
              key={event.eventId}
              className={`flex cursor-pointer items-start gap-2.5 border-b border-[#eff2f1] px-3 py-2 ${
                isSelected ? "bg-petrol-bg" : "hover:bg-panel-2"
              }`}
            >
              <Checkbox checked={isSelected} onChange={() => toggle(event.eventId)} color="#0f717d" size="xs" mt={3} />
              <span className="min-w-0 flex-1">
                <span className="flex items-baseline gap-2 text-[13px]">
                  <span className="font-semibold">{eventTypeLabels[event.eventType] ?? event.eventType}</span>
                  <span className={`text-[11.5px] font-semibold ${severityTextColors[event.severity]}`}>
                    {severityLabels[event.severity]}
                  </span>
                  <span className="ml-auto text-[11.5px] whitespace-nowrap text-text-3">
                    EVT-{event.eventId} · {formatDateTime(event.occurredAtUtc)}
                  </span>
                </span>
                <span className="mt-0.5 flex gap-2 text-[11.5px]">
                  <span className="font-medium">{event.serviceCode}</span>
                  {event.summary && <span className="truncate text-text-3">{event.summary}</span>}
                </span>
              </span>
            </label>
          );
        })}
      </div>

      <div className="mt-2 flex items-center gap-2 text-[11.5px] text-text-3">
        {selectedIds.length === 0 ? (
          "No events selected"
        ) : (
          <>
            <span>
              <b className="font-semibold text-text">{selectedIds.length}</b> selected
            </span>
            <UnstyledButton onClick={() => onChange([])} className="text-[11.5px] font-medium text-petrol">
              Clear
            </UnstyledButton>
          </>
        )}
      </div>
    </div>
  );
}
