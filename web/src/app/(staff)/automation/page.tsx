import type { Metadata } from "next";
import { AutomationScreen } from "./automation-screen";

export const metadata: Metadata = { title: "Automation" };

export default function Page() {
  return <AutomationScreen />;
}
