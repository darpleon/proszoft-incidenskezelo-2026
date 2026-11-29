export type ConflictField = "title" | "description" | "status" | "priority" | "assignee";

export interface IRevisionConflict {
  field: ConflictField;
  currentRevision: number;
  currentValue: string;
  changedBy: string | null;
  changedAtUtc: string | null;
}

export interface ILinkedEventConflict {
  eventId: number;
  incidentId: string;
  linkedBy: string | null;
  linkedAtUtc: string | null;
}
