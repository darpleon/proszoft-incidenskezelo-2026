import axiosInstance from "./axios.config";
import { aiRequestTimeoutMs } from "~/constants/constants";
import type { AiModel, IAiAnalysis, IStoredAiAnalysis } from "~/interfaces/IAiAnalysis";
import type { IEvent } from "~/interfaces/IEvent";
import type { IHealth } from "~/interfaces/IHealth";
import type { IComment } from "~/interfaces/IComment";
import type { ICreateIncidentRequest, IIncident, IncidentPriority, IncidentStatus } from "~/interfaces/IIncident";
import type { IRejectedEvent } from "~/interfaces/IRejectedEvent";
import type { IIncidentChange } from "~/interfaces/IIncidentChange";
import type { IService } from "~/interfaces/IService";
import type { IAssignableUser, ILoginResponse, IUser, UserRole } from "~/interfaces/IUser";

const Health = {
  getHealth: () => axiosInstance.get<IHealth>(`/Health`),
};

const User = {
  login: (email: string, password: string) => axiosInstance.post<ILoginResponse>(`/users/login`, { email, password }),
  register: (name: string, email: string, password: string) => axiosInstance.post<IUser>(`/users/register`, { name, email, password }),
  getSetupStatus: () => axiosInstance.get<{ needsSetup: boolean }>(`/users/setup`),
  createFirstAdmin: (name: string, email: string, password: string) => axiosInstance.post<IUser>(`/users/setup`, { name, email, password }),
  getMe: () => axiosInstance.get<IUser>(`/users/me`),
  getUsers: () => axiosInstance.get<IUser[]>(`/users`),
  getAssignable: () => axiosInstance.get<IAssignableUser[]>(`/users/assignable`),
  getRoles: () => axiosInstance.get<UserRole[]>(`/users/roles`),
  updateRole: (userId: number, role: UserRole) => axiosInstance.put<IUser>(`/users/${userId}/role`, { role }),
  setActive: (userId: number, isActive: boolean) => axiosInstance.put<IUser>(`/users/${userId}/active`, { isActive }),
};

const Incident = {
  getAll: (params?: URLSearchParams) => axiosInstance.get<IIncident[]>(`/incidents`, { params }),
  getById: (id: string) => axiosInstance.get<IIncident>(`/incidents/${id}`),
  create: (request: ICreateIncidentRequest) => axiosInstance.post<IIncident>(`/incidents`, request),
  getEvents: (id: string) => axiosInstance.get<IEvent[]>(`/incidents/${id}/events`),
  getHistory: (id: string) => axiosInstance.get<IIncidentChange[]>(`/incidents/${id}/history`),
  linkEvents: (id: string, eventIds: number[]) => axiosInstance.post<IEvent[]>(`/incidents/${id}/events`, { eventIds }),
  updateTitle: (id: string, title: string, expectedRevision: number) =>
    axiosInstance.patch<IIncident>(`/incidents/${id}/title`, { title, expectedRevision }),
  updateDescription: (id: string, description: string, expectedRevision: number) =>
    axiosInstance.patch<IIncident>(`/incidents/${id}/description`, { description, expectedRevision }),
  updateStatus: (id: string, status: IncidentStatus, expectedRevision: number) =>
    axiosInstance.patch<IIncident>(`/incidents/${id}/status`, { status, expectedRevision }),
  updatePriority: (id: string, priority: IncidentPriority, expectedRevision: number) =>
    axiosInstance.patch<IIncident>(`/incidents/${id}/priority`, { priority, expectedRevision }),
  updateAssignee: (id: string, assigneeUserId: number | null, expectedRevision: number) =>
    axiosInstance.patch<IIncident>(`/incidents/${id}/assignee`, { assigneeUserId, expectedRevision }),
  getComments: (id: string) => axiosInstance.get<IComment[]>(`/incidents/${id}/comments`),
  addComment: (id: string, body: string) => axiosInstance.post<IComment>(`/incidents/${id}/comments`, { body }),
  updateComment: (id: string, commentIndex: number, body: string, expectedRevision: number) =>
    axiosInstance.patch<IComment>(`/incidents/${id}/comments/${commentIndex}`, { body, expectedRevision }),
};

const Event = {
  getLatest: () => axiosInstance.get<IEvent[]>(`/events`),
  getUnlinked: () => axiosInstance.get<IEvent[]>(`/events`, { params: { unlinked: true } }),
};

const RejectedEvent = {
  getLatest: () => axiosInstance.get<IRejectedEvent[]>(`/rejected-events`),
};

const Ai = {
  analyze: (incidentId: string, model: AiModel) =>
    axiosInstance.post<IAiAnalysis>(`/ai/analyze/${incidentId}`, { model }, { timeout: aiRequestTimeoutMs }),

  getLatest: (incidentId: string) =>
    axiosInstance.get<IStoredAiAnalysis>(`/ai/analyze/${incidentId}`),
};

const Service = {
  getAll: () => axiosInstance.get<IService[]>(`/services`),
};

const api = { Health, User, Incident, Event, RejectedEvent, Service, Ai };

export default api;
