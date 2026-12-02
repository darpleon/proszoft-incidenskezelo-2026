import { IconAlertCircle, IconAlertOctagon, IconAlertTriangle, IconInfoCircle, type Icon } from "@tabler/icons-react";
import type { IncidentPriority } from "~/interfaces/IIncident";
import { priorityLabels, priorityTextColors } from "~/lib/labels";

const priorityIcons: Record<IncidentPriority, Icon> = {
  Low: IconInfoCircle,
  Medium: IconAlertCircle,
  High: IconAlertTriangle,
  Critical: IconAlertOctagon,
};

export function PriorityIcon({ priority }: { priority: IncidentPriority }) {
  const PriorityShape = priorityIcons[priority];

  return (
    <PriorityShape
      size={14}
      stroke={2.5}
      className={`shrink-0 ${priorityTextColors[priority]}`}
      aria-label={`${priorityLabels[priority]} priority`}
      role="img"
    />
  );
}
