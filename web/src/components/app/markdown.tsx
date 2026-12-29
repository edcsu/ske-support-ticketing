import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";

/** Shows markdown. Raw HTML in the text is left out, so an article can't sneak in a script. */
export function MarkdownText({ children }: { children: string }) {
  return (
    <div className="prose-text">
      <Markdown
        remarkPlugins={[remarkGfm]}
        components={{ a: ({ href, children: text }) => <a href={href} target={href?.startsWith("http") ? "_blank" : undefined} rel="noopener noreferrer">{text}</a> }}
      >
        {children}
      </Markdown>
    </div>
  );
}
