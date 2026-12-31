import { Link, useSearchParams } from "react-router-dom";
import type { BootstrapResponse } from "../api/contracts";
import { useTelemetryStatus } from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import { gameOptionLabel, gameSupport } from "../telemetry/presentation";
import { telemetryPill } from "../ui/TelemetryStatusPill";
import { GaragePage } from "./GaragePage";
import { HistoryPage } from "./HistoryPage";
import { ProfilePage } from "./ProfilePage";
import { RecordsPage } from "./RecordsPage";
import {
  AiSettingsSection,
  ConnectionSettings,
  DataSection,
  PendingSection,
} from "./SettingsPage";
import styles from "./DataPage.module.css";

const sections = [
  { id: "connection", label: "游戏与连接", hostOnly: true },
  { id: "ai", label: "AI 与语音", hostOnly: true },
  { id: "backup", label: "项目与备份", hostOnly: true },
  { id: "records", label: "记录与车库", hostOnly: false },
] as const;

type SectionId = (typeof sections)[number]["id"];

const recordViews = [
  { id: "history", label: "历史与复盘" },
  { id: "garage", label: "车库" },
  { id: "profile", label: "驾驶画像" },
  { id: "ai-records", label: "AI 对话与提案" },
] as const;

type RecordViewId = (typeof recordViews)[number]["id"];

const aiViews = [
  { id: "model", label: "AI 模型" },
  { id: "voice", label: "语音与按键" },
] as const;

type AiViewId = (typeof aiViews)[number]["id"];

export function DataPage({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const [searchParams] = useSearchParams();
  const telemetryQuery = useTelemetryStatus();
  const telemetry = telemetryQuery.data;
  const setup = usePreparationStore((state) => state.setup);
  const strategy = usePreparationStore((state) => state.strategy);
  const visibleSections = sections.filter((section) => bootstrap.isHost || !section.hostOnly);
  const requestedSection = searchParams.get("section");
  const fallbackSection: SectionId = bootstrap.isHost ? "connection" : "records";
  const activeSection = (visibleSections.some((section) => section.id === requestedSection)
    ? requestedSection
    : fallbackSection) as SectionId;

  const requestedView = searchParams.get("view");
  const activeRecordView = (recordViews.some((view) => view.id === requestedView)
    ? requestedView
    : "history") as RecordViewId;
  const activeAiView = (aiViews.some((view) => view.id === requestedView)
    ? requestedView
    : "model") as AiViewId;

  const support = telemetry ? gameSupport(bootstrap.telemetryGames, telemetry.game) : undefined;
  const pill = telemetry ? telemetryPill(telemetry, support) : null;
  const currentGameLabel = support?.optionLabel ?? (telemetry ? gameOptionLabel(bootstrap.telemetryGames, telemetry.game) : "读取中");

  const sectionNav = (
    <nav className={styles.tabs} aria-label="数据分区">
      {visibleSections.map((section) => (
        <Link
          key={section.id}
          to={`/data?section=${section.id}`}
          className={activeSection === section.id ? styles.tabActive : styles.tab}
          aria-current={activeSection === section.id ? "page" : undefined}
        >
          {section.label}
        </Link>
      ))}
    </nav>
  );

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <span className="eyebrow">Data &amp; Settings · Local-first</span>
          <div className="page-title">
            <h1>数据与设置</h1>
            <span className="chip green">本机数据</span>
          </div>
          <div className="page-sub">
            项目与遥测都保存在本机程序目录的 data 文件夹，不写入浏览器存储、不上传任何数据。
            {setup && strategy ? " 调教与计划输入仍保留在当前会话中。" : ""}
          </div>
        </div>
        <div className="page-actions">
          <Link to="/help" className="btn btn-ghost">
            声明与帮助
          </Link>
        </div>
      </div>

      <section className="data-hero" aria-label="本机数据摘要">
        <div className="stat">
          <span className="label">当前游戏</span>
          <span className="value mono" style={{ fontSize: 21 }}>{currentGameLabel}</span>
          <span className="hint">PitWall {bootstrap.appVersion}</span>
        </div>
        <div className="stat">
          <span className="label">游戏通道</span>
          <span className="value mono">
            {bootstrap.telemetryGames.length}
            <small>个</small>
          </span>
          <span className="hint">由主机支持目录提供</span>
        </div>
        <div className="stat">
          <span className="label">遥测</span>
          <span className="value mono" style={{ fontSize: 21 }}>{pill?.text ?? "读取中"}</span>
          <span className="hint">{telemetry?.receiving ? `UDP ${telemetry.port}` : "当前未监听"}</span>
        </div>
        <div className="stat">
          <span className="label">存储</span>
          <span className="value mono" style={{ fontSize: 21 }}>本机</span>
          <span className="hint">服务端版本化 JSON · 不使用 localStorage</span>
        </div>
      </section>

      {sectionNav}

      {activeSection === "records" ? (
        <div className={styles.content}>
          <nav className={styles.subTabs} aria-label="记录与车库分区">
            {recordViews.map((view) => (
              <Link
                key={view.id}
                to={`/data?section=records&view=${view.id}`}
                className={activeRecordView === view.id ? styles.subTabActive : styles.subTab}
                aria-current={activeRecordView === view.id ? "page" : undefined}
              >
                {view.label}
              </Link>
            ))}
            <Link to="/setup#setup-tests" className={styles.crossLink}>
              测试与校准（前往调教页）
            </Link>
          </nav>
          <div style={{ marginTop: 16 }}>
            {activeRecordView === "history" && (
              <HistoryPage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />
            )}
            {activeRecordView === "garage" && (
              <GaragePage
                isHost={bootstrap.isHost}
                csrfToken={bootstrap.csrfToken}
                game={telemetry?.game ?? "F1_25"}
              />
            )}
            {activeRecordView === "profile" && (
              <ProfilePage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />
            )}
            {activeRecordView === "ai-records" && <RecordsPage isHost={bootstrap.isHost} />}
          </div>
        </div>
      ) : (
        <section className={styles.content} aria-live="off">
          {activeSection === "connection" && <ConnectionSettings bootstrap={bootstrap} />}
          {activeSection === "ai" && (
            <div className={styles.aiLayout}>
              <nav className={styles.subTabs} aria-label="AI 与语音分区">
                {aiViews.map((view) => (
                  <Link
                    key={view.id}
                    to={`/data?section=ai&view=${view.id}`}
                    className={activeAiView === view.id ? styles.subTabActive : styles.subTab}
                    aria-current={activeAiView === view.id ? "page" : undefined}
                  >
                    {view.label}
                  </Link>
                ))}
              </nav>
              {activeAiView === "model" && <AiSettingsSection bootstrap={bootstrap} />}
              {activeAiView === "voice" && (
                <PendingSection
                  title="语音与按键"
                  description="语音只在本机使用，模型离线运行，原始录音不上传也不保存。没有可用工程师 AI 时语音入口保持不可用。"
                  status="尚未选择音频设备与按键"
                />
              )}
            </div>
          )}
          {activeSection === "backup" && <DataSection bootstrap={bootstrap} />}
        </section>
      )}
    </div>
  );
}
