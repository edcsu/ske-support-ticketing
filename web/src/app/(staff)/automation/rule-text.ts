import type { RuleField, RuleInfo, RuleTrigger } from "@/lib/types";

export const triggerLabels: Record<RuleTrigger, string> = {
  Created: "A ticket is created",
  Updated: "A ticket changes",
  DueSoon: "A ticket is due soon",
  Overdue: "A ticket goes overdue",
};

export const fieldLabels: Record<RuleField, string> = {
  Priority: "Priority",
  Status: "Status",
  Category: "Category",
  Channel: "Channel",
  Company: "Company",
  Team: "Team",
  Tag: "Tag",
  SubjectContains: "Subject has the words",
};

type NameOf = (id: string) => string | undefined;

/** "Priority is Urgent or High" */
export function conditionText({ field, values }: RuleInfo["conditions"][number], nameOf: NameOf) {
  const shown = values.map((v) => nameOf(v) ?? v).join(" or ");
  return field === "SubjectContains" ? `the subject has "${shown}"` : `${fieldLabels[field].toLowerCase()} is ${shown}`;
}

export function actionTexts(a: RuleInfo["actions"], nameOf: NameOf) {
  return [
    a.autoAssign && "assign it to someone automatically",
    a.assignTo && `assign it to ${nameOf(a.assignTo) ?? "someone who left"}`,
    a.setTeam && `give it to ${nameOf(a.setTeam) ?? "a team that's gone"}`,
    a.setPriority && `set priority to ${a.setPriority}`,
    a.addTags.length > 0 && `add ${a.addTags.map((t) => `"${t}"`).join(", ")}`,
    a.notifyAssignee && "tell the assignee",
    a.notifyPeople.length > 0 && `tell ${a.notifyPeople.map((p) => nameOf(p) ?? "someone who left").join(", ")}`,
  ].filter((text): text is string => !!text);
}
