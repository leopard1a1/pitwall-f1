import { useEffect, useRef, useState } from "react";
import { Link, NavLink, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import type {
  BootstrapResponse,
  GameTelemetrySupportDto,
  TelemetryStatusDto,
} from "../api/contracts";
import { useHostSettings, useTelemetryStatus } from "../api/queries";
import { useUiStore } from "../state/uiStore";
import { LiveTelemetryBridge } from "../telemetry/LiveTelemetryBridge";
import { emptyTelemetry, gameOptionLabel, gameSupport, weatherLabel } from "../telemetry/presentation";
import { BrandMark } from "../ui/BrandMark";
import { EngineerPanel } from "../ui/EngineerPanel";
import { Icon, type IconName } from "../ui/Icon";
import { TelemetryStatusPill } from "../ui/TelemetryStatusPill";
import { DashboardPage } from "../pages/DashboardPage";
import { GaragePage } from "../pages/GaragePage";
import { HistoryPage } from "../pages/HistoryPage";
import { NotFoundPage } from "../pages/NotFoundPage";
import { PreparePage } from "../pages/PreparePage";
import { ProfilePage } from "../pages/ProfilePage";
import { RecordsPage } from "../pages/RecordsPage";
import { SettingsPage } from "../pages/SettingsPage";
import styles from "./AppShell.module.css";

interface NavItem {
  to: string;
  label: string;
  shortLabel: string;
  icon: IconName;
  end?: boolean;
}

const primaryNav: NavItem[] = [
  { to: "/", label: "驾驶台", shortLabel: "驾驶台", icon: "dashboard", end: true },
  { to: "/prepare", label: "备战", shortLabel: "备战", icon: "prepare" },
  { to: "/history", label: "历史", shortLabel: "历史", icon: "history" },
  { to: "/profile", label: "我的驾驶", shortLabel: "驾驶", icon: "profile" },
  { to: "/garage", label: "车库", shortLabel: "车库", icon: "garage" },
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
  if (support && !support.liveTelemetryEnabled) return "本地方案 · 未启用实时遥测";
  if (!telemetry.receiving) return "尚未开始接收";
  switch (telemetry.connectionState) {
    case "Connected":
      return "正在接收游戏数据";
    case "Interrupted":
      return "超过 3 秒未收到有效数据";
    default:
      return "等待游戏发送 UDP 数据";
  }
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
            <NavLink to="/records" className={styles.secondaryLink}>
              <Icon name="data" size={17} />
              <span>记录</span>
            </NavLink>
          )}
          <NavLink to="/settings" className={styles.secondaryLink}>
            <Icon name="settings" size={17} />
            <span>设置</span>
          </NavLink>
          <NavLink to="/settings?section=about" className={styles.textLink}>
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
    if (collapsed) {
      return;
    }

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        toggleEngineer();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [collapsed, toggleEngineer]);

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
    if (location.pathname === "/") {
      return;
    }

    if (autoSwitchEnabled) {
      navigate("/");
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
    if (location.pathname === "/") {
      setStartPrompt(null);
    }
  }, [location.pathname]);
  const conditions =
    session?.airTemperatureC != null && session.trackTemperatureC != null
      ? `${weatherLabel(session.weather)} · ${session.airTemperatureC}°C / 赛道 ${session.trackTemperatureC}°C`
      : "待识别";

  return (
    <div className={styles.shell}>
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
            <strong>{session?.trackName ?? "待识别"}</strong>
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
            type="button"
            className={styles.engineerButton}
            onClick={toggleEngineer}
            aria-label="切换工程师面板"
            aria-expanded={!collapsed}
            title={collapsed ? "打开工程师面板" : "关闭工程师面板"}
          >
            <Icon name="engineer" size={17} />
            <span>工程师</span>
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
                <Link to="/history" className="button button-primary">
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
                <Link to="/" className="button button-primary">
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
                <DashboardPage
                  isHost={bootstrap.isHost}
                  csrfToken={bootstrap.csrfToken}
                  telemetry={telemetry}
                  telemetrySupport={support}
                />
              }
            />
            <Route path="/prepare" element={<PreparePage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />} />
            <Route path="/history" element={<HistoryPage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />} />
            <Route path="/profile" element={<ProfilePage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />} />
            <Route path="/garage" element={<GaragePage isHost={bootstrap.isHost} csrfToken={bootstrap.csrfToken} />} />
            <Route path="/settings" element={<SettingsPage bootstrap={bootstrap} />} />
            <Route path="/records" element={<RecordsPage isHost={bootstrap.isHost} />} />
            <Route path="*" element={<NotFoundPage />} />
          </Routes>
        </div>
      </main>

      {!collapsed && (
        <div className={styles.engineerBackdrop} aria-hidden="true" onClick={toggleEngineer} />
      )}
      <EngineerPanel csrfToken={bootstrap.csrfToken} isHost={bootstrap.isHost} />

      <nav className={styles.bottomNav} aria-label="移动端主导航">
        <NavContent compact telemetry={telemetry} isHost={bootstrap.isHost} />
      </nav>
      <LiveTelemetryBridge bootstrap={bootstrap} />
    </div>
  );
}
