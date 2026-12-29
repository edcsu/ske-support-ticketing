import type { Metadata } from "next";
import { ArticleEditor } from "./article-editor";

export const metadata: Metadata = { title: "Article" };

/** /knowledge-base/new starts an empty one. */
export default async function ArticlePage({ params }: PageProps<"/knowledge-base/[id]">) {
  const { id } = await params;
  return <ArticleEditor id={id === "new" ? null : id} />;
}
