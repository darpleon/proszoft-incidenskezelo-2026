import { Title } from "@mantine/core";
import type { ReactNode } from "react";
import { AffectedServices } from "./AffectedServices";
import { AssigneeMenu } from "./AssigneeMenu";
import { FieldConflict, type ConflictAction } from "./ConflictNote";
import { DetailField } from "./DetailField";
import { IncidentRef } from "./IncidentRef";
import { InlineEdit, type InlineEditConflict } from "./InlineEdit";
import { PriorityMenu } from "./PriorityMenu";
import { StatusMenu } from "./StatusMenu";
import type { IIncident, IncidentPriority, IncidentStatus } from "~/interfaces/IIncident";
import type { IAssignableUser } from "~/interfaces/IUser";
import { formatAge } from "~/lib/format";
import { isOpen } from "~/lib/labels";
import { INCIDENT_TITLE_MAX_LENGTH } from "~/lib/validation";

export type HeaderFieldConflict = {
  field: "status" | "priority" | "assignee";
  message: ReactNode;
  actions: ConflictAction[];
};

type IncidentDetailHeaderProps = {
  incident: IIncident;
  assignableUsers: IAssignableUser[];
  titleConflict: InlineEditConflict | null;
  fieldConflict: HeaderFieldConflict | null;
  onTitleSave: (title: string, expectedRevision: number) => Promise<boolean>;
  onTitleCancel: () => void;
  onStatusChange: (status: IncidentStatus) => void;
  onPriorityChange: (priority: IncidentPriority) => void;
  onAssigneeChange: (assigneeUserId: number | null) => void;
};

export function IncidentDetailHeader({
  incident,
  assignableUsers,
  titleConflict,
  fieldConflict,
  onTitleSave,
  onTitleCancel,
  onStatusChange,
  onPriorityChange,
  onAssigneeChange,
}: IncidentDetailHeaderProps) {
  const conflictProps = (field: HeaderFieldConflict["field"]) => ({
    opened: fieldConflict?.field === field,
    message: fieldConflict?.message,
    actions: fieldConflict?.actions,
  });

  return (
    <div className="px-[22px] pt-[22px] max-[680px]:px-4">
      <IncidentRef id={incident.id} />
      <div className="mt-[3px] max-w-[60ch]">
        <InlineEdit
          key={incident.id}
          value={incident.title}
          revision={incident.revisions.title}
          label="Title"
          maxLength={INCIDENT_TITLE_MAX_LENGTH}
          onSave={onTitleSave}
          onCancel={onTitleCancel}
          conflict={titleConflict}
          inputClassName="h-auto min-h-0 py-1 text-2xl leading-tight font-semibold tracking-tight max-[680px]:text-xl"
        >
          <Title order={1} className="text-2xl leading-tight font-semibold tracking-tight max-[680px]:text-xl">
            {incident.title}
          </Title>
        </InlineEdit>
      </div>

      <div className="mt-[22px] flex flex-wrap items-start gap-y-3">
        <DetailField label="Status">
          <FieldConflict {...conflictProps("status")}>
            <StatusMenu status={incident.status} onChange={onStatusChange} />
          </FieldConflict>
        </DetailField>

        <DetailField label="Priority">
          <FieldConflict {...conflictProps("priority")}>
            <PriorityMenu priority={incident.priority} onChange={onPriorityChange} />
          </FieldConflict>
        </DetailField>

        <DetailField label="Assignee">
          <FieldConflict {...conflictProps("assignee")}>
            <AssigneeMenu
              users={assignableUsers}
              assigneeUserId={incident.assigneeUserId}
              assigneeName={incident.assigneeName}
              onChange={onAssigneeChange}
            />
          </FieldConflict>
        </DetailField>

        <DetailField label="Services">
          <AffectedServices services={incident.affectedServices} />
        </DetailField>

        <DetailField label="Open for">
          <span className={isOpen(incident.status) ? "text-crit" : "font-medium text-text-2"} suppressHydrationWarning>
            {formatAge(incident.createdAtUtc)}
          </span>
        </DetailField>
      </div>
    </div>
  );
}
