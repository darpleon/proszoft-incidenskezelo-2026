import { NavLink, useLocation } from "react-router";
import type { IIncident } from "~/interfaces/IIncident";
import { formatAge } from "~/lib/format";
import { priorityColors, statusLabels } from "~/lib/labels";

type IncidentListItemProps = {
  incident: IIncident;
};

export function IncidentListItem({ incident }: IncidentListItemProps) {
  const { search } = useLocation();

  return (
    <NavLink
      to={{ pathname: `/incidents/${incident.id}`, search }}
      className={({ isActive }) =>
        `group relative block border-b border-line py-2.5 pr-4 pl-[13px] transition-colors motion-reduce:transition-none ${
          isActive ? "bg-petrol-bg" : "hover:bg-panel-2"
        }`
      }
    >
      <span className={`absolute top-2 bottom-2 left-0 w-[3px] rounded-r-sm ${priorityColors[incident.priority]}`} />

      <span className="mb-1 block text-[13px] leading-snug font-medium tracking-[-0.01em] group-aria-[current=page]:font-semibold">
        {incident.title}
      </span>
      <span className="flex items-center gap-[7px] text-[11.5px] text-text-2">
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
