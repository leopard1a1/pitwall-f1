import { Link } from "react-router-dom";
import { PageHeader } from "./PageHeader";
import styles from "./pages.module.css";

export function NotFoundPage() {
  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="404"
        title="没有找到这个页面"
        description="链接可能已经失效，或者页面并不属于当前 PitWall。七个一级入口始终保留在主导航中。"
      />
      <section className={`surface ${styles.emptyState}`}>
        <div>
          <h2>回到总览</h2>
          <p>当前条件、调校与计划摘要、最近记录和下一步操作都在总览。</p>
          <Link to="/" className="button button-primary">
            返回总览
          </Link>
        </div>
      </section>
    </div>
  );
}
