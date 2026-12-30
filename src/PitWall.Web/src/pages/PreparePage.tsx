import { useSearchParams } from "react-router-dom";
import { PageHeader } from "./PageHeader";
import { ReadinessPanel } from "./ReadinessPanel";
import { SetupWorkbench } from "./SetupWorkbench";
import { StrategyWorkbench } from "./StrategyWorkbench";
import styles from "./pages.module.css";

const views = [
  { id: "readiness", label: "就绪检查" },
  { id: "setup", label: "调教工作台" },
  { id: "strategy", label: "比赛策略与赛道倍率" },
] as const;

type PrepareView = (typeof views)[number]["id"];

export function PreparePage({ isHost, csrfToken }: { isHost: boolean; csrfToken: string }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const requested = searchParams.get("view");
  const active = (views.some((view) => view.id === requested) ? requested : "readiness") as PrepareView;
  const selectView = (view: PrepareView) => {
    const next = new URLSearchParams(searchParams);
    next.set("view", view);
    setSearchParams(next, { replace: true });
  };

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="RACE PREPARATION"
        title="备战"
        description="使用下拉菜单在就绪检查、调教和策略之间切换；每次只显示一个独立页面，避免长页面滚动。保存的是本地方案版本，不会写入游戏。"
      />
      <div className={styles.preparePicker}>
        <label htmlFor="prepare-view">备战页面</label>
        <select
          id="prepare-view"
          value={active}
          onChange={(event) => selectView(event.target.value as PrepareView)}
        >
          {views.map((view) => (
            <option key={view.id} value={view.id}>{view.label}</option>
          ))}
        </select>
        <p>切换页面不会重置已保存的方案；未保存的本地预览会在离开该页面后丢弃。</p>
      </div>
      <div hidden={active !== "readiness"}>
        <ReadinessPanel isHost={isHost} csrfToken={csrfToken} />
      </div>
      <div hidden={active !== "setup"}>
        <SetupWorkbench isHost={isHost} csrfToken={csrfToken} />
      </div>
      <div hidden={active !== "strategy"}>
        <StrategyWorkbench csrfToken={csrfToken} />
      </div>
    </div>
  );
}
