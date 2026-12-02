import { NavLink, useLocation } from "react-router";
import type { IIncident } from "~/interfaces/IIncident";
import { formatAge } from "~/lib/format";
import { statusLabels } from "~/lib/labels";
import { PriorityIcon } from "./PriorityIcon";

type IncidentListItemProps = {
  incident: IIncident;
};

export function IncidentListItem({ incident }: IncidentListItemProps) {
  const { search } = useLocation();

  return (
    <NavLink
      to={{ pathname: `/incidents/${incident.id}`, search }}
      className={({ isActive }) =>
        `group block border-b border-line px-4 py-2.5 transition-colors motion-reduce:transition-none ${
          isActive ? "bg-petrol-bg" : "hover:bg-panel-2"
        }`
      }
    >
      <span className="mb-1 block text-[13px] leading-snug font-medium tracking-[-0.01em] group-aria-[current=page]:font-semibold">
        {incident.title}
      </span>
      <span className="flex items-center gap-[7px] text-[11.5px] text-text-2">
        <PriorityIcon priority={incident.priority} />
        {incident.assigneeUserId === null ? (
          <span className="font-semibold text-high">Unassigned</span>
        ) : (
          <span>{statusLabels[incident.status]}</span>
        )}
        <span className="ml-auto text-text-3" suppressHydrationWarning>
          {formatAge(incident.createdAtUtc)}
        </span>
      </span>
    </NavLink>
  );
}
