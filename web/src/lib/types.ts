import type { components } from "./api-types";

type Schemas = components["schemas"];

export type Me = Schemas["Me"];
export type UserRole = Schemas["UserRole"];
export type StaffMember = Schemas["StaffMember"];
export type TeamInfo = Schemas["TeamInfo"];

export type TicketStatus = Schemas["TicketStatus"];
export type TicketPriority = Schemas["TicketPriority"];
export type TicketChannel = Schemas["TicketChannel"];
export type TicketRow = Schemas["TicketRow"];
export type TicketDetails = Schemas["TicketDetails"];
export type TicketRef = Schemas["TicketRef"];
export type CommentView = Schemas["CommentView"];
export type Lookups = Schemas["Lookups"];
export type SavedReplyInfo = Schemas["SavedReplyInfo"];
export type SavedViewInfo = Schemas["SavedViewInfo"];
export type SlaInfo = Schemas["SlaInfo"];
export type CategoryInfo = Schemas["CategoryInfo"];
export type UpdateTickets = Schemas["UpdateTicketsCommand"];
export type DocumentInfo = Schemas["DocumentInfo"];
/** The old and new values can be anything, which the generated type can't say. */
export type AuditEntry = Omit<Schemas["AuditEntry"], "oldValues" | "newValues"> & {
  oldValues: Record<string, unknown>;
  newValues: Record<string, unknown>;
};
export type CustomerRow = Schemas["CustomerRow"];

export type Dashboard = Schemas["Dashboard"];
export type Report = Schemas["Report"];
export type AlertInfo = Schemas["AlertInfo"];
export type AlertKind = Schemas["AlertKind"];
export type ArticleRow = Schemas["ArticleRow"];
export type ArticleDetails = Schemas["ArticleDetails"];
export type RuleInfo = Schemas["RuleInfo"];
export type RuleField = Schemas["RuleField"];
export type RuleTrigger = Schemas["RuleTrigger"];
export type FlagDetails = Schemas["FlagDetails"];
export type FlagAttribute = Schemas["FlagAttribute"];

export const statuses: TicketStatus[] = ["New", "Open", "Pending", "Resolved", "Closed"];
export const priorities: TicketPriority[] = ["Urgent", "High", "Medium", "Low"];
export const channels: TicketChannel[] = ["Email", "Chat", "Phone", "Web"];
