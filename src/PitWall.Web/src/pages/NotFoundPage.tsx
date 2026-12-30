import { Link } from "react-router-dom";
import { PageHeader } from "./PageHeader";
import styles from "./pages.module.css";

export function NotFoundPage() {
  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="404"
        title="没有找到这个页面"
        description="链接可能已经失效，或者页面并不属于 PitWall 1.0。"
      />
      <section className={`surface ${styles.emptyState}`}>
        <div>
          <h2>回到驾驶台</h2>
          <p>实时摘要、比赛计划和下一步操作都在驾驶台。</p>
          <Link to="/" className="button button-primary">
            返回驾驶台
          </Link>
        </div>
      </section>
    </div>
  );
}

