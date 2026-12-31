import { useEffect, useRef, useState } from "react";
import { Link, Navigate, NavLink, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import type {
  BootstrapResponse,
  GameTelemetrySupportDto,
  TelemetryStatusDto,
} from "../api/contracts";
import { useHostSettings, useTelemetryStatus } from "../api/queries";
import { useUiStore } from "../state/uiStore";
import { useTrackContext } from "../state/trackContext";
import { LiveTelemetryBridge } from "../telemetry/LiveTelemetryBridge";
import { emptyTelemetry, gameOptionLabel, gameSupport, weatherLabel } from "../telemetry/presentation";
import { BrandMark } from "../ui/BrandMark";
import { EngineerPanel } from "../ui/EngineerPanel";
import { Icon, type IconName } from "../ui/Icon";
import { TelemetryStatusPill } from "../ui/TelemetryStatusPill";
import { DataPage } from "../pages/DataPage";
import { HelpPage } from "../pages/HelpPage";
import { LivePage } from "../pages/LivePage";
import { NotFoundPage } from "../pages/NotFoundPage";
import { OverviewPage } from "../pages/OverviewPage";
import { PlanPage } from "../pages/PlanPage";
import { SetupPage } from "../pages/SetupPage";
import { TracksPage } from "../pages/TracksPage";
import styles from "./AppShell.module.css";

interface NavItem {
  to: string;
  label: string;
  shortLabel: string;
  icon: IconName;
  end?: boolean;
}

const primaryNav: NavItem[] = [
  { to: "/", label: "总览", shortLabel: "总览", icon: "dashboard", end: true },
  { to: "/setup", label: "调教", shortLabel: "调教", icon: "prepare" },
  { to: "/tracks", label: "赛道", shortLabel: "赛道", icon: "track" },
  { to: "/plan", label: "计划", shortLabel: "计划", icon: "strategy" },
  { to: "/live", label: "实时", shortLabel: "实时", icon: "live" },
  { to: "/data", label: "数据", shortLabel: "数据", icon: "data" },
  { to: "/help", label: "声明与帮助", shortLabel: "帮助", icon: "help" },
];

function Clock() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  return (
    <time className={styles.clock} dateTime={now.toISOString()} aria-label="当前时间">
      {now.toLocaleTimeString("zh-CN", { hour12: false, hour: "2-digit", minute: "2-digit", second: "2-digit" })}
    </time>
  );
}

function channelHint(
  telemetry: TelemetryStatusDto,
  support?: GameTelemetrySupportDto,
): string {
  if (support && !support.liveTelemetryEnabled) return "该游戏未启用实时遥测";
  if (!telemetry.receiving) return "已停止 · 端口未监听";
  switch (telemetry.connectionState) {
    case "Connected":
      return `接收中 · 游戏 UDP ${telemetry.port || 20777}`;
    case "Interrupted":
      return "数据中断 · 超过 3 秒未收到有效帧";
    default:
      return "监听等待 · 端口已监听，尚无有效数据";
  }
}

function withQuery(path: string, params: URLSearchParams): string {
  const query = params.toString();
  return query ? `${path}?${query}` : path;
}

function PrepareRedirect() {
  const location = useLocation();
  const params = new URLSearchParams(location.search);
  const view = params.get("view");
  params.delete("view");
  if (view === "setup") {
    return <Navigate to={`${withQuery("/setup", params)}${location.hash}`} replace />;
  }
  if (view === "strategy") {
    return <Navigate to={`${withQuery("/plan", params)}${location.hash}`} replace />;
  }
  params.set("view", "readiness");
  return <Navigate to={`${withQuery("/plan", params)}${location.hash}`} replace />;
}

function SettingsRedirect({ isHost }: { isHost: boolean }) {
  const location = useLocation();
  const params = new URLSearchParams(location.search);
  const section = params.get("section") ?? (isHost ? "connection" : "history");
  params.delete("section");
  params.delete("view");
  if (section === "about") {
    return <Navigate to={`${withQuery("/help", params)}${location.hash}`} replace />;
  }
  if (section === "connection" && isHost) {
    params.set("section", "connection");
    return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
  }
  if (section === "ai" && isHost) {
    params.set("section", "ai");
    params.set("view", "model");
    return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
  }
  if (section === "voice" && isHost) {
    params.set("section", "ai");
    params.set("view", "voice");
    return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
  }
  if (section === "data" && isHost) {
    params.set("section", "backup");
    return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
  }
  params.set("section", "records");
  params.set("view", "history");
  return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
}

function RecordsRedirect({ view }: { view: "history" | "garage" | "profile" | "ai-records" }) {
  const location = useLocation();
  const params = new URLSearchParams(location.search);
  params.set("section", "records");
  params.set("view", view);
  return <Navigate to={`${withQuery("/data", params)}${location.hash}`} replace />;
}

function SimpleRedirect({ to }: { to: string }) {
  const location = useLocation();
  return <Navigate to={`${to}${location.search}${location.hash}`} replace />;
}

function NavContent({
  compact = false,
  telemetry,
  support,
  isHost = false,
}: {
  compact?: boolean;
  telemetry: TelemetryStatusDto;
  support?: GameTelemetrySupportDto;
  isHost?: boolean;
}) {
  return (
    <div className={styles.navContent}>
      <p className={styles.navHeading}>导航</p>
      <nav className={styles.navList} aria-label="主导航">
        {primaryNav.map((item) => (
          <NavLink
            key={item.to}
            to={item.to}
            end={item.end}
            title={item.label}
            aria-label={item.label}
            className={({ isActive }) => `${styles.navLink} ${isActive ? styles.navLinkActive : ""}`}
          >
            <Icon name={item.icon} size={19} />
            <span>{compact ? item.shortLabel : item.label}</span>
          </NavLink>
        ))}
      </nav>
      {!compact && (
        <>
          <div className={styles.sidebarSpacer} />
          <div className={styles.channelCard}>
            <div className={styles.channelTitle}>
              <span className={styles.channelDot} aria-hidden="true" />
              游戏通道
            </div>
            <div className={styles.channelValue}>
              {support?.optionLabel ?? gameOptionLabel([], telemetry.game)} · UDP {telemetry.port || 20777}
            </div>
            <div className={styles.channelHint}>{channelHint(telemetry, support)}</div>
          </div>
          {isHost && (
            <NavLink to="/data?section=records&view=ai-records" className={styles.secondaryLink}>
              <Icon name="data" size={17} />
              <span>记录</span>
            </NavLink>
          )}
          <NavLink to="/help" className={styles.textLink}>
            免责声明
          </NavLink>
          <p className={styles.unofficial}>非官方粉丝工具 · DeepSeek Harness 辅助生成</p>
        </>
      )}
    </div>
  );
}

function isRaceSession(sessionType: string | null | undefined): boolean {
  if (!sessionType) return false;
  if (sessionType.includes("排位") || sessionType.includes("练习")) return false;
  return sessionType.includes("冲刺") || sessionType.includes("正赛");
}

export function AppShell({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const collapsed = useUiStore((state) => state.engineerCollapsed);
  const toggleEngineer = useUiStore((state) => state.toggleEngineerCollapsed);
  const location = useLocation();
  const navigate = useNavigate();
  const telemetryQuery = useTelemetryStatus();
  const telemetry = telemetryQuery.data ?? emptyTelemetry();
  const trackContext = useTrackContext(telemetry.game);
  const support = gameSupport(bootstrap.telemetryGames, telemetry.game);
  const session = telemetry.session;
  const settingsQuery = useHostSettings(bootstrap.isHost);
  const autoSwitchResolved = !bootstrap.isHost || !settingsQuery.isLoading;
  const autoSwitchEnabled = settingsQuery.data?.autoSwitchToLive ?? true;
  const [autoNotice, setAutoNotice] = useState<string | null>(null);
  const [startPrompt, setStartPrompt] = useState<string | null>(null);
  const [dismissedEndSession, setDismissedEndSession] = useState<string | null>(null);
  const observedRace = useRef<{ initialized: boolean; activeId: string | null }>({
    initialized: false,
    activeId: null,
  });
  const activeRaceId =
    session !== null &&
    session !== undefined &&
    isRaceSession(session.sessionType) &&
    session.hasActiveSession &&
    !session.complete
      ? (session.sessionId ?? "unknown")
      : null;
  const completedRace =
    session !== null &&
    session !== undefined &&
    isRaceSession(session.sessionType) &&
    session.complete
      ? session
      : null;
  const showEndBanner = completedRace !== null && dismissedEndSession !== (completedRace.sessionId ?? "unknown");

  useEffect(() => {
    if (!telemetryQuery.data) {
      return;
    }

    if (!observedRace.current.initialized) {
      observedRace.current = { initialized: true, activeId: activeRaceId };
      return;
    }

    if (!activeRaceId || activeRaceId === observedRace.current.activeId) {
      if (!activeRaceId) {
        observedRace.current.activeId = null;
      }
      return;
    }

    if (!autoSwitchResolved) {
      return;
    }

    observedRace.current.activeId = activeRaceId;
    if (location.pathname === "/live") {
      return;
    }

    if (autoSwitchEnabled) {
      navigate("/live");
      setStartPrompt(null);
      setAutoNotice("比赛开始，已自动切换到实时视图（仅页内导航；未弹全屏、未抢系统焦点）。");
    } else {
      setAutoNotice(null);
      setStartPrompt(session?.sessionType ?? "正赛");
    }
  }, [
    telemetryQuery.data,
    activeRaceId,
    autoSwitchResolved,
    autoSwitchEnabled,
    location.pathname,
    navigate,
    session?.sessionType,
  ]);

  useEffect(() => {
    if (location.pathname === "/live") {
      setStartPrompt(null);
    }
  }, [location.pathname]);

  useEffect(() => {
    if (!location.hash) {
      return;
    }
    const timer = window.setTimeout(() => {
      const id = decodeURIComponent(location.hash.slice(1));
      const target = document.getElementById(id);
      if (target && typeof target.scrollIntoView === "function") {
        target.scrollIntoView({ block: "start" });
      }
    }, 0);
    return () => window.clearTimeout(timer);
  }, [location.pathname, location.hash]);

  const conditions =
    session?.airTemperatureC != null && session.trackTemperatureC != null
      ? `${weatherLabel(session.weather)} · ${session.airTemperatureC}°C / 赛道 ${session.trackTemperatureC}°C`
      : "待识别";

  return (
    <div className={`${styles.shell} ${!collapsed ? styles.shellEngineerOpen : ""}`}>
      <a className="skip-link" href="#main-content">
        跳到主要内容
      </a>
      <header className={styles.topbar}>
        <div className={styles.topBrand}>
          <BrandMark />
        </div>
        <div className={styles.context} aria-label="当前比赛上下文">
          <span className={styles.contextItem}>
            <small>游戏</small>
            <strong>{support?.optionLabel ?? gameOptionLabel(bootstrap.telemetryGames, telemetry.game)}</strong>
          </span>
          <span className={styles.contextItem}>
            <small>赛道</small>
            <strong>{trackContext.trackName ?? "待选择"}</strong>
          </span>
          <span className={styles.contextItem}>
            <small>车队</small>
            <strong>未设置</strong>
          </span>
          <span className={styles.contextItem}>
            <small>赛制</small>
            <strong>{session?.sessionType ?? "未设置"}</strong>
          </span>
          <span className={styles.contextItem}>
            <small>天气 / 温度</small>
            <strong>{conditions}</strong>
          </span>
        </div>
        <div className={styles.topActions}>
          <button
            id="ai-engineer-toggle"
            type="button"
            className={styles.engineerButton}
            onClick={toggleEngineer}
            aria-label={collapsed ? "打开 AI 工程师" : "关闭 AI 工程师"}
            aria-expanded={!collapsed}
            aria-controls="engineer-panel"
            title={collapsed ? "打开工程师面板" : "关闭工程师面板"}
          >
            <Icon name="engineer" size={17} />
            <span>AI 工程师</span>
          </button>
          <span className={styles.connection}>
            <TelemetryStatusPill status={telemetry} support={support} />
          </span>
          <Clock />
        </div>
      </header>

      <aside className={styles.sidebar} aria-label="侧栏">
        <NavContent telemetry={telemetry} support={support} isHost={bootstrap.isHost} />
      </aside>

      <main id="main-content" className={styles.main} tabIndex={-1}>
        <div className={styles.content}>
          {showEndBanner && completedRace && (
            <div className={styles.raceBanner} role="status" aria-label="比赛结束提示">
              <span>
                <strong>比赛结束 · 查看复盘</strong>{" "}
                {completedRace.trackName} · {completedRace.sessionType} 已归档；实时画面保留，不会强制跳转。
              </span>
              <div className={styles.raceBannerActions}>
                <Link to="/data?section=records&view=history" className="button button-primary">
                  查看复盘
                </Link>
                <button
                  type="button"
                  className="button button-secondary"
                  onClick={() => setDismissedEndSession(completedRace.sessionId ?? "unknown")}
                >
                  关闭提示
                </button>
              </div>
            </div>
          )}
          {autoNotice && (
            <div className={styles.raceBanner} role="status" aria-label="自动切换提示">
              <span>{autoNotice}</span>
              <button type="button" className="button button-secondary" onClick={() => setAutoNotice(null)}>
                知道了
              </button>
            </div>
          )}
          {startPrompt && !completedRace && (
            <div className={styles.raceBanner} role="status" aria-label="比赛开始提示">
              <span>
                比赛已开始（{startPrompt}）。自动切换实时视图已关闭，当前停留在原页面；可手动进入实时视图。
              </span>
              <div className={styles.raceBannerActions}>
                <Link to="/live" className="button button-primary">
                  进入实时视图
                </Link>
                <button type="button" className="button button-secondary" onClick={() => setStartPrompt(null)}>
                  忽略
                </button>
              </div>
            </div>
          )}
          <Routes>
            <Route
              path="/"
              element={
                <OverviewPage
                  bootstrap={bootstrap}
                  telemetry={telemetry}
                  telemetrySupport={support}
                />
              }
            />
            <Route
              path="/setup"
              element={<SetupPage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} game={telemetry.game} />}
            />
            <Route
              path="/tracks"
              element={<TracksPage game={telemetry.game} telemetry={telemetry} telemetrySupport={support} />}
            />
            <Route
              path="/plan"
              element={<PlanPage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} game={telemetry.game} />}
            />
            <Route
              path="/live"
              element={
                <LivePage
                  isHost={bootstrap.isHost}
                  csrfToken={bootstrap.csrfToken}
                  telemetry={telemetry}
                  telemetrySupport={support}
                />
              }
            />
            <Route path="/data" element={<DataPage bootstrap={bootstrap} />} />
            <Route path="/help" element={<HelpPage bootstrap={bootstrap} />} />
            <Route path="/dashboard" element={<SimpleRedirect to="/" />} />
            <Route path="/prepare" element={<PrepareRedirect />} />
            <Route path="/history" element={<RecordsRedirect view="history" />} />
            <Route path="/history/*" element={<RecordsRedirect view="history" />} />
            <Route path="/garage" element={<RecordsRedirect view="garage" />} />
            <Route path="/profile" element={<RecordsRedirect view="profile" />} />
            <Route path="/records" element={<RecordsRedirect view="ai-records" />} />
            <Route path="/settings" element={<SettingsRedirect isHost={bootstrap.isHost} />} />
            <Route path="*" element={<NotFoundPage />} />
          </Routes>
        </div>
      </main>

      <EngineerPanel csrfToken={bootstrap.csrfToken} isHost={bootstrap.isHost} />

      <nav className={styles.bottomNav} aria-label="移动端主导航">
        <NavContent compact telemetry={telemetry} isHost={bootstrap.isHost} />
      </nav>
      <LiveTelemetryBridge bootstrap={bootstrap} />
    </div>
  );
}
