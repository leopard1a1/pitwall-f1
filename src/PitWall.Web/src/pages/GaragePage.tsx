import { PageHeader } from "./PageHeader";
import { PerformancePanel, SetupLibraryPanel } from "./GaragePanels";
import { StrategyLibraryPanel } from "./StrategyLibraryPanel";
import styles from "./pages.module.css";

export function GaragePage({ isHost, csrfToken }: { isHost: boolean; csrfToken: string }) {
  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="GARAGE"
        title="车库"
        description="管理车队性能快照、调教版本与比赛策略版本。历史版本不会被原地覆盖。"
      />
      <PerformancePanel csrfToken={csrfToken} />
      <SetupLibraryPanel isHost={isHost} csrfToken={csrfToken} />
      <StrategyLibraryPanel isHost={isHost} csrfToken={csrfToken} />
      <p className={styles.hint}>
        删除旧调教/策略版本只允许主机在对应库中逐项确认，最新版本受保护；清空画像与删除比赛尚未开放。
        {!isHost && " 局域网设备可以新增非破坏性性能快照、调教/策略版本并复制方案，但不能删除。"}
      </p>
    </div>
  );
}
