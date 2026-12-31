import { useSearchParams } from "react-router-dom";
import type { GameTitle } from "../api/contracts";
import { usePreparationStore } from "../state/preparationStore";
import { ReadinessPanel } from "./ReadinessPanel";
import { StrategyWorkbench } from "./StrategyWorkbench";
import styles from "./PlanPage.module.css";

const planViews = [
  { id: "strategy", label: "比赛策略" },
  { id: "readiness", label: "就绪检查" },
] as const;

type PlanView = (typeof planViews)[number]["id"];

export function PlanPage({ isHost, csrfToken, game }: { isHost: boolean; csrfToken: string; game: GameTitle }) {
  const [searchParams, setSearchParams] = useSearchParams();
  const active: PlanView = searchParams.get("view") === "readiness" ? "readiness" : "strategy";
  const strategy = usePreparationStore((state) => state.strategy);
  const selectView = (view: PlanView) => {
    const next = new URLSearchParams(searchParams);
    next.set("view", view);
    setSearchParams(next, { replace: true });
  };
  const stateLabel = !strategy
    ? "未生成"
    : strategy.savedCurrent
      ? strategy.savedVersionNumber !== null
        ? `已保存 v${strategy.savedVersionNumber}`
        : "已保存"
      : strategy.savedVersionNumber !== null
        ? "预览已过期"
        : "未保存";
  const sub = strategy
    ? `${strategy.trackName.trim() || "赛道未设置"} · ${strategy.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · ${strategy.totalLaps} 圈 · ${strategy.isWet ? "湿地" : "干地"}`
    : "设定赛制、赛程、风险偏好与进站输入，生成主/备选策略；所有结果只是本地建议，不会操作游戏。";

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <span className="eyebrow">RACE STRATEGY · ENGINE BASELINE</span>
          <div className="page-title">
            <h1>比赛计划</h1>
            <span className={`chip ${strategy?.savedCurrent ? "green" : ""}`}>{stateLabel}</span>
          </div>
          <div className="page-sub">{sub}</div>
        </div>
        <div className="page-actions">
          <nav className={styles.tabs} aria-label="计划分区">
            {planViews.map((view) => (
              <button
                key={view.id}
                type="button"
                className={styles.tab}
                aria-current={active === view.id ? "page" : undefined}
                onClick={() => selectView(view.id)}
              >
                {view.label}
              </button>
            ))}
          </nav>
        </div>
      </div>

      <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6 }}>
        切换分区不会重置当前输入、已保存版本或就绪状态；离开计划页会卸载本页本地预览，已保存的方案仍保留。当前界面只提供既有主/备选策略与就绪检查，不补造导出或 Top 3 按钮。
      </p>

      <div hidden={active !== "strategy"}>
        <StrategyWorkbench csrfToken={csrfToken} game={game} />
      </div>
      <div hidden={active !== "readiness"}>
        <ReadinessPanel isHost={isHost} csrfToken={csrfToken} />
      </div>
    </div>
  );
}
