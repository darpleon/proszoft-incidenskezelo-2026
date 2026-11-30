import { Button, Tabs } from "@mantine/core";
import { IconFileDescription, IconHistory, IconLink, IconMessage, IconSparkles, IconTimelineEvent } from "@tabler/icons-react";
import { isAxiosError } from "axios";
import { useRef, useState, type ReactNode } from "react";
import { useRevalidator } from "react-router";
import api from "~/api/api";
import { AiAnalysisPanel } from "~/components/AiAnalysisPanel";
import { CommentForm } from "~/components/CommentForm";
import { CommentList } from "~/components/CommentList";
import { EmptyState } from "~/components/EmptyState";
import { EventsTable } from "~/components/EventsTable";
import { FormAlert } from "~/components/FormAlert";
import { IncidentDetailHeader, type HeaderFieldConflict } from "~/components/IncidentDetailHeader";
import { IncidentHistory } from "~/components/IncidentHistory";
import { IncidentOverview } from "~/components/IncidentOverview";
import type { InlineEditConflict } from "~/components/InlineEdit";
import { LinkEventsModal } from "~/components/LinkEventsModal";
import useAuth from "~/hooks/useAuth";
import type { IComment } from "~/interfaces/IComment";
import type { ConflictField, IRevisionConflict } from "~/interfaces/IConflict";
import type { IEvent } from "~/interfaces/IEvent";
import type { IIncident, IncidentPriority, IncidentStatus } from "~/interfaces/IIncident";
import type { IIncidentChange } from "~/interfaces/IIncidentChange";
import type { IAssignableUser } from "~/interfaces/IUser";
import { formatTime } from "~/lib/format";
import { allowedNextStatuses, priorityLabels, statusLabels } from "~/lib/labels";
import type { Route } from "./+types/incident-detail";

type ConflictValue = string | number | null;

type PendingConflict = {
  incidentId: string;
  field: ConflictField;
  mine: ConflictValue;
  changedBy: string | null;
  changedAtUtc: string | null;
};

function TabCount({ count, highlighted = false }: { count: number; highlighted?: boolean }) {
  return (
    <span
      className={`grid h-[17px] min-w-[17px] place-items-center rounded-full px-[5px] text-[10px] font-semibold ${
        highlighted ? "bg-petrol text-white" : "bg-[#eff2f1] text-text-2"
      }`}
    >
      {count}
    </span>
  );
}

function readConflict(error: unknown): IRevisionConflict | null {
  if (isAxiosError(error) && error.response?.status === 409 && error.response.data?.title === "Revision conflict") {
    return error.response.data;
  }
  return null;
}

function currentValue(incident: IIncident, field: ConflictField): ConflictValue {
  const values: Record<ConflictField, ConflictValue> = {
    title: incident.title,
    description: incident.description,
    status: incident.status,
    priority: incident.priority,
    assignee: incident.assigneeUserId,
  };
  return values[field];
}

function whoAndWhen(conflict: PendingConflict): ReactNode {
  return (
    <>
      <b className="font-semibold text-text">{conflict.changedBy ?? "Someone"}</b>
      {conflict.changedAtUtc && ` at ${formatTime(conflict.changedAtUtc)}`}
    </>
  );
}

function linkHighlights(events: IEvent[], seenIds: Set<number>, history: IIncidentChange[], currentUserId: number | undefined) {
  const highlights: Record<number, string> = {};
  let linkedByOthers = 0;

  for (const event of events.filter((evt) => !seenIds.has(evt.eventId))) {
    const link = [...history].reverse().find((change) => change.kind === "eventLinked" && change.newValue === String(event.eventId));
    const byMe = link?.actorUserId !== undefined && link.actorUserId === currentUserId;
    const who = byMe ? "you" : (link?.actorName ?? "the system");
    highlights[event.eventId] = link ? `Linked ${formatTime(link.occurredAtUtc)} by ${who}` : "Linked while you had this page open";
    if (!byMe) linkedByOthers++;
  }

  return { highlights, linkedByOthers };
}

export async function clientLoader({ params }: Route.ClientLoaderArgs) {
  try {
    const [incident, assignableUsers, events, history, comments] = await Promise.all([
      api.Incident.getById(params.incidentId),
      api.User.getAssignable(),
      api.Incident.getEvents(params.incidentId),
      api.Incident.getHistory(params.incidentId),
      api.Incident.getComments(params.incidentId),
    ]);
    return {
      incident: incident.data,
      assignableUsers: assignableUsers.data,
      events: events.data,
      history: history.data,
      comments: comments.data,
      loadError: null,
    };
  } catch (error) {
    const isMissing = isAxiosError(error) && (error.response?.status === 404 || error.response?.status === 400);
    return {
      incident: null,
      assignableUsers: [] as IAssignableUser[],
      events: [] as IEvent[],
      history: [] as IIncidentChange[],
      comments: [] as IComment[],
      loadError: isMissing ? "Incident not found." : "The incident could not be loaded.",
    };
  }
}

function changeErrorMessage(error: unknown) {
  if (isAxiosError(error) && error.response?.status === 409) {
    if (error.response.data?.title === "Revision conflict") {
      return typeof error.response.data?.commentIndex === "number"
        ? "Someone else edited this comment. The list has been refreshed."
        : "Someone else changed this incident. The page has been refreshed.";
    }
    return "This status change is not allowed.";
  }
  if (isAxiosError(error) && error.response?.status === 400 && typeof error.response.data?.detail === "string") {
    return error.response.data.detail;
  }
  if (isAxiosError(error) && error.response?.status === 403 && typeof error.response.data?.detail === "string") {
    return error.response.data.detail;
  }
  return "The change could not be saved. Please try again.";
}

export default function IncidentDetail({ loaderData }: Route.ComponentProps) {
  const { incident, assignableUsers, events, history, comments, loadError } = loaderData;
  const { user } = useAuth();
  const revalidator = useRevalidator();
  const [changeError, setChangeError] = useState<{ incidentId: string; message: string } | null>(null);
  const [conflict, setConflict] = useState<PendingConflict | null>(null);
  const [isLinkOpen, setIsLinkOpen] = useState(false);
  const seenEventIds = useRef(new Map<string, Set<number>>());

  if (!incident) {
    return <EmptyState>{loadError}</EmptyState>;
  }

  if (!seenEventIds.current.has(incident.id)) {
    seenEventIds.current.set(incident.id, new Set(events.map((event) => event.eventId)));
  }
  const { highlights, linkedByOthers } = linkHighlights(events, seenEventIds.current.get(incident.id)!, history, user?.userId);

  const saveChange = async (field: ConflictField, mine: ConflictValue, request: () => Promise<unknown>) => {
    setChangeError(null);
    setConflict(null);
    let saved = true;
    try {
      await request();
    } catch (error) {
      saved = false;
      const revisionConflict = readConflict(error);
      if (revisionConflict) {
        setConflict({
          incidentId: incident.id,
          field,
          mine,
          changedBy: revisionConflict.changedBy,
          changedAtUtc: revisionConflict.changedAtUtc,
        });
      } else {
        setChangeError({ incidentId: incident.id, message: changeErrorMessage(error) });
      }
    }
    await revalidator.revalidate();
    return saved;
  };

  const changeTitle = (title: string, expectedRevision: number) =>
    saveChange("title", title, () => api.Incident.updateTitle(incident.id, title, expectedRevision));

  const changeDescription = (description: string, expectedRevision: number) =>
    saveChange("description", description, () => api.Incident.updateDescription(incident.id, description, expectedRevision));

  const changeStatus = (status: IncidentStatus) => {
    if (status === incident.status) return;
    saveChange("status", status, () => api.Incident.updateStatus(incident.id, status, incident.revisions.status));
  };

  const changePriority = (priority: IncidentPriority) => {
    if (priority === incident.priority) return;
    saveChange("priority", priority, () => api.Incident.updatePriority(incident.id, priority, incident.revisions.priority));
  };

  const changeAssignee = (assigneeUserId: number | null) => {
    if (assigneeUserId === incident.assigneeUserId) return;
    saveChange("assignee", assigneeUserId, () =>
      api.Incident.updateAssignee(incident.id, assigneeUserId, incident.revisions.assignee),
    );
  };

  const activeConflict =
    conflict?.incidentId === incident.id && conflict.mine !== currentValue(incident, conflict.field) ? conflict : null;
  const dismissConflict = () => setConflict(null);

  const textConflict = (field: "title" | "description"): InlineEditConflict | null =>
    activeConflict?.field === field
      ? {
          message: (
            <>
              {whoAndWhen(activeConflict)} saved a new {field} while you were editing. Your text is not saved yet.
            </>
          ),
          savedLabel: `Saved version by ${activeConflict.changedBy ?? "someone"}`,
        }
      : null;

  const valueLabel = (field: HeaderFieldConflict["field"], value: ConflictValue) => {
    if (field === "status") return statusLabels[value as IncidentStatus];
    if (field === "priority") return priorityLabels[value as IncidentPriority];
    return assignableUsers.find((assignable) => assignable.userId === value)?.name ?? "Unassigned";
  };

  const applyMine = (field: HeaderFieldConflict["field"], mine: ConflictValue) => {
    if (field === "status") changeStatus(mine as IncidentStatus);
    if (field === "priority") changePriority(mine as IncidentPriority);
    if (field === "assignee") changeAssignee(mine as number | null);
  };

  const headerConflict = (): HeaderFieldConflict | null => {
    if (!activeConflict || activeConflict.field === "title" || activeConflict.field === "description") return null;

    const { field, mine } = activeConflict;
    const current = valueLabel(field, currentValue(incident, field));
    const mineLabel = valueLabel(field, mine);
    const canApply = field !== "status" || allowedNextStatuses[incident.status].includes(mine as IncidentStatus);

    return {
      field,
      message: (
        <>
          Not saved. {whoAndWhen(activeConflict)} set it to <b className="font-semibold text-text">{current}</b>, after you
          opened the page. You picked <b className="font-semibold text-text">{mineLabel}</b>
          {canApply ? "." : `, which is not possible from ${current}.`}
        </>
      ),
      actions: canApply
        ? [
            { label: `Set to ${mineLabel} anyway`, onClick: () => applyMine(field, mine), primary: true },
            { label: `Keep ${current}`, onClick: dismissConflict },
          ]
        : [{ label: "OK", onClick: dismissConflict, primary: true }],
    };
  };

  const afterLink = async () => {
    await revalidator.revalidate();
  };

  const saveComment = async (request: () => Promise<unknown>) => {
    setChangeError(null);
    try {
      await request();
    } catch (error) {
      setChangeError({ incidentId: incident.id, message: changeErrorMessage(error) });
    }
    await revalidator.revalidate();
  };

  const addComment = (body: string) => saveComment(() => api.Incident.addComment(incident.id, body));

  const editComment = (comment: IComment, body: string) =>
    saveComment(() => api.Incident.updateComment(incident.id, comment.commentIndex, body, comment.bodyRevision));

  return (
    <>
      <IncidentDetailHeader
        incident={incident}
        assignableUsers={assignableUsers}
        titleConflict={textConflict("title")}
        fieldConflict={headerConflict()}
        onTitleSave={changeTitle}
        onTitleCancel={dismissConflict}
        onStatusChange={changeStatus}
        onPriorityChange={changePriority}
        onAssigneeChange={changeAssignee}
      />

      {changeError?.incidentId === incident.id && (
        <div className="mx-[22px] mt-4 max-[680px]:mx-4">
          <FormAlert title="Change not saved" message={changeError.message} />
        </div>
      )}

      <Tabs key={incident.id} defaultValue="overview" color="#0f717d" className="flex min-h-0 flex-1 flex-col">
        <Tabs.List className="mx-[22px] mt-[22px] max-[680px]:mx-4">
          <Tabs.Tab value="overview" leftSection={<IconFileDescription size={14} />}>
            Overview
          </Tabs.Tab>
          <Tabs.Tab value="events" leftSection={<IconTimelineEvent size={14} />} rightSection={<TabCount count={events.length} highlighted={linkedByOthers > 0} />}>
            Events
          </Tabs.Tab>
          <Tabs.Tab value="comments" leftSection={<IconMessage size={14} />} rightSection={<TabCount count={comments.length} />}>
            Comments
          </Tabs.Tab>
          <Tabs.Tab value="ai" leftSection={<IconSparkles size={14} />}>
            AI analysis
          </Tabs.Tab>
          <Tabs.Tab value="history" leftSection={<IconHistory size={14} />}>
            History
          </Tabs.Tab>
        </Tabs.List>

        <div className="min-h-0 flex-1 overflow-y-auto p-[22px] max-[920px]:overflow-visible max-[680px]:px-4">
          <Tabs.Panel value="overview">
            <IncidentOverview
              incident={incident}
              descriptionConflict={textConflict("description")}
              onDescriptionSave={changeDescription}
              onDescriptionCancel={dismissConflict}
            />
          </Tabs.Panel>
          <Tabs.Panel value="events">
            <div className="mb-3 flex items-center gap-3">
              {linkedByOthers > 0 && (
                <span className="text-[13px] text-petrol">
                  {linkedByOthers === 1 ? "1 event was" : `${linkedByOthers} events were`} linked while you had this page open.
                </span>
              )}
              <Button
                variant="default"
                size="xs"
                leftSection={<IconLink size={14} />}
                onClick={() => setIsLinkOpen(true)}
                className="ml-auto"
              >
                Link events
              </Button>
            </div>
            {events.length > 0 ? (
              <EventsTable events={events} highlights={highlights} />
            ) : (
              <EmptyState>No linked events yet.</EmptyState>
            )}
            <LinkEventsModal incidentId={incident.id} opened={isLinkOpen} onClose={() => setIsLinkOpen(false)} onLinked={afterLink} />
          </Tabs.Panel>
          <Tabs.Panel value="comments">
            <CommentList comments={comments} currentUserId={user?.userId} onEdit={editComment} />
            <div className="mt-4 border-t border-line pt-4">
              <CommentForm onSubmit={addComment} />
            </div>
          </Tabs.Panel>
          <Tabs.Panel value="ai">
            <AiAnalysisPanel incidentId={incident.id} events={events} />
          </Tabs.Panel>
          <Tabs.Panel value="history">
            <IncidentHistory changes={history} />
          </Tabs.Panel>
        </div>
      </Tabs>
    </>
  );
}
