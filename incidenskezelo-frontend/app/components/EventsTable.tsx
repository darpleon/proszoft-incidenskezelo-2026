import { IconExternalLink } from "@tabler/icons-react";
import { Link } from "react-router";
import type { IEvent } from "~/interfaces/IEvent";
import { formatDateTime } from "~/lib/format";
import { eventTypeLabels, severityLabels, severityTextColors } from "~/lib/labels";
import { tableCell, tableHeaderCell } from "~/lib/tableClasses";

type EventsTableProps = {
  events: IEvent[];
  highlights?: Record<number, string>;
  showIncident?: boolean;
};

export function EventsTable({ events, highlights = {}, showIncident = false }: EventsTableProps) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[720px] border-collapse text-[13px]">
        <thead>
          <tr>
            <th className={tableHeaderCell}>ID</th>
            <th className={tableHeaderCell}>Occurred</th>
            <th className={tableHeaderCell}>Source</th>
            <th className={tableHeaderCell}>Event</th>
            <th className={tableHeaderCell}>Severity</th>
            {showIncident && <th className={tableHeaderCell}>Incident</th>}
          </tr>
        </thead>
        <tbody>
          {events.map((event) => (
            <tr
              key={event.eventId}
              className={highlights[event.eventId] ? "bg-petrol-bg" : "hover:bg-panel-2"}
            >
              <td className={`${tableCell} whitespace-nowrap text-text-2`}>EVT-{event.eventId}</td>
              <td className={`${tableCell} whitespace-nowrap text-text-2`}>{formatDateTime(event.occurredAtUtc)}</td>
              <td className={`${tableCell} font-medium whitespace-nowrap`}>{event.serviceCode}</td>
              <td className={tableCell}>
                {eventTypeLabels[event.eventType] ?? event.eventType}
                {event.summary && <span className="mt-1 block text-[11.5px] leading-snug text-text-3">{event.summary}</span>}
                {highlights[event.eventId] && (
                  <span className="mt-1 block text-[11.5px] leading-snug text-petrol">{highlights[event.eventId]}</span>
                )}
              </td>
              <td className={`${tableCell} font-semibold whitespace-nowrap ${severityTextColors[event.severity]}`}>
                {severityLabels[event.severity]}
              </td>
              {showIncident && (
                <td className={`${tableCell} whitespace-nowrap`}>
                  {event.incidentId ? (
                    <Link
                      to={`/incidents/${event.incidentId}`}
                      className="inline-flex items-center gap-1 text-petrol hover:underline"
                    >
                      <IconExternalLink size={14} />
                      Open incident
                    </Link>
                  ) : (
                    <span className="text-text-3">Not linked</span>
                  )}
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
