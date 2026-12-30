import styles from "./BrandMark.module.css";

interface BrandMarkProps {
  large?: boolean;
}

export function BrandMark({ large = false }: BrandMarkProps) {
  return (
    <div className={large ? `${styles.brand} ${styles.large}` : styles.brand} aria-label="PitWall · F1 工程师台">
      <div className={styles.mark} aria-hidden="true">
        <span className={styles.red} />
        <span className={styles.line} />
        <span className={`${styles.line} ${styles.short}`} />
      </div>
      <div>
        <div className={styles.wordmark}>PITWALL</div>
        <div className={styles.subtitle}>F1 工程师台</div>
      </div>
    </div>
  );
}
