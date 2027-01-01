import type { Metadata } from "next";
import { ArticlesScreen } from "./articles-screen";

export const metadata: Metadata = { title: "Knowledge base" };

export default function Page() {
  return <ArticlesScreen />;
}
