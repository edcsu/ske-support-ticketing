import type { Metadata } from "next";
import { HelpArticle } from "./help-article";

export const metadata: Metadata = { title: "Help" };

export default async function HelpArticlePage({ params }: PageProps<"/portal/help/[slug]">) {
  return <HelpArticle slug={(await params).slug} />;
}
