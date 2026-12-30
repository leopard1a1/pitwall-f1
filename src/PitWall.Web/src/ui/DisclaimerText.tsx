import type { DisclaimerDto } from "../api/contracts";
import styles from "./DisclaimerText.module.css";

interface DisclaimerTextProps {
  document: DisclaimerDto;
}

export function DisclaimerText({ document }: DisclaimerTextProps) {
  const blocks = document.fullText.split(/\n{2,}/).map((block) => block.trim()).filter(Boolean);
  return (
    <article className={styles.disclaimer} aria-label="完整免责声明">
      <h3>{document.title}</h3>
      {blocks.slice(1).map((block) => (
        <p key={block}>{block}</p>
      ))}
      <p className={styles.version}>声明版本 {document.version} · 校验值 {document.hash.slice(0, 16)}…</p>
    </article>
  );
}

