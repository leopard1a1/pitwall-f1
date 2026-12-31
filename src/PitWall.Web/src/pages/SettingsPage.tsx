import { useEffect, useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type { BootstrapResponse, GameTitle, RacePlanThresholds } from "../api/contracts";
import { gameSupport } from "../telemetry/presentation";
import {
  useAiHostStatus,
  useDataDirectoryInfo,
  useDisclaimer,
  useHostSettings,
  useOpenDataDirectory,
  useRestartHost,
  useTelemetryStatus,
  useTestAi,
  useUpdateAiConfig,
  useUpdateHostSettings,
} from "../api/queries";
import { BrandMark } from "../ui/BrandMark";
import { DisclaimerText } from "../ui/DisclaimerText";
import { PageHeader } from "./PageHeader";
import styles from "./SettingsPage.module.css";

const sections = [
  { id: "connection", label: "游戏与连接", hostOnly: true },
  { id: "ai", label: "AI 模型", hostOnly: true },
  { id: "voice", label: "语音与按键", hostOnly: true },
  { id: "data", label: "数据与备份", hostOnly: true },
  { id: "about", label: "关于与免责声明", hostOnly: false },
] as const;

type SectionId = (typeof sections)[number]["id"];

export function SettingsPage({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const [searchParams] = useSearchParams();
  const requested = searchParams.get("section") ?? (bootstrap.isHost ? "connection" : "about");
  const visibleSections = sections.filter((section) => bootstrap.isHost || !section.hostOnly);
  const active = (visibleSections.some((section) => section.id === requested)
    ? requested
    : "about") as SectionId;

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="SYSTEM"
        title="设置"
        description={
          bootstrap.isHost
            ? "这里只配置主机能力。所有业务资料保存在程序目录的 data 文件夹，不写入浏览器存储。"
            : "局域网设备只提供只读的关于与免责声明。语音、端口、AI 密钥、数据目录和删除操作由主机独占。"
        }
      />

      <div className={styles.layout}>
        <nav className={styles.tabs} aria-label="设置分区">
          {visibleSections.map((section) => (
            <Link
              key={section.id}
              to={`/settings?section=${section.id}`}
              className={active === section.id ? styles.tabActive : styles.tab}
              aria-current={active === section.id ? "page" : undefined}
            >
              {section.label}
            </Link>
          ))}
        </nav>
        <section className={styles.content} aria-live="off">
          {active === "about" && <AboutSection bootstrap={bootstrap} />}
          {active === "connection" && bootstrap.isHost && <ConnectionSettings bootstrap={bootstrap} />}
          {active === "ai" && bootstrap.isHost && (
            <AiSettingsSection bootstrap={bootstrap} />
          )}
          {active === "voice" && bootstrap.isHost && (
            <PendingSection
              title="语音与按键"
              description="语音只在本机使用，模型离线运行，原始录音不上传也不保存。没有可用工程师 AI 时语音入口保持不可用。"
              status="尚未选择音频设备与按键"
            />
          )}
          {active === "data" && bootstrap.isHost && (
            <DataSection bootstrap={bootstrap} />
          )}
        </section>
      </div>
    </div>
  );
}

export function AboutSection({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const disclaimer = useDisclaimer();
  return (
    <div className={styles.about}>
      <div className={styles.aboutBrand}>
        <BrandMark large />
        {!bootstrap.hasProductionBrandAssets && (
          <p className={styles.placeholderNote}>
            当前使用的是醒目的“DEV”开发占位图标。正式发布前必须替换为经授权取得的旧项目图标；不会使用游戏官方素材。
          </p>
        )}
      </div>
      <dl className={styles.metaList}>
        <div>
          <dt>程序版本</dt>
          <dd>{bootstrap.appVersion}</dd>
        </div>
        <div>
          <dt>免责声明版本</dt>
          <dd>{bootstrap.confirmation.version}</dd>
        </div>
      </dl>
      <div className={styles.toolNote}>
        <h2>关于开发辅助工具</h2>
        <p>
          DeepSeek Harness 是开发阶段使用的 AI 编程助手，用于生成、修改和整理页面、交互、文案及代码；它不是 PitWall 的运行依赖，也不是产品运营者或游戏权利方。运行时“工程师 AI”由用户按需配置，未配置不影响内置算法和离线核心功能。
        </p>
      </div>
      {disclaimer.isLoading && <p>正在读取完整免责声明…</p>}
      {disclaimer.isError && (
        <p role="alert">
          完整声明暂时无法读取。
          <button type="button" className="button button-secondary" onClick={() => void disclaimer.refetch()}>
            重试
          </button>
        </p>
      )}
      {disclaimer.data && (
        <div className={styles.disclaimerCard}>
          <DisclaimerText document={disclaimer.data} />
        </div>
      )}
    </div>
  );
}

export function AiSettingsSection({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const statusQuery = useAiHostStatus(true);
  const update = useUpdateAiConfig(bootstrap.csrfToken);
  const test = useTestAi(bootstrap.csrfToken);
  const [mode, setMode] = useState<"Unconnected" | "Local" | "External">("Unconnected");
  const [baseUrl, setBaseUrl] = useState("");
  const [model, setModel] = useState("");
  const [timeoutSeconds, setTimeoutSeconds] = useState("30");
  const [apiKey, setApiKey] = useState("");
  const [clearKey, setClearKey] = useState(false);

  const revision = statusQuery.data?.revision;
  useEffect(() => {
    if (statusQuery.data) {
      setMode(statusQuery.data.mode);
      setBaseUrl(statusQuery.data.baseUrl ?? "");
      setModel(statusQuery.data.model ?? "");
      setTimeoutSeconds(String(statusQuery.data.timeoutSeconds));
    }
  }, [revision, statusQuery.data]);

  if (statusQuery.isLoading) return <p role="status">正在读取 AI 配置…</p>;
  if (statusQuery.isError || !statusQuery.data) {
    return (
      <p role="alert">
        无法读取 AI 配置。
        <button type="button" className="button button-secondary" onClick={() => void statusQuery.refetch()}>重试</button>
      </p>
    );
  }
  const data = statusQuery.data;
  const messageOf = (error: unknown) =>
    error instanceof ApiRequestError ? `${error.message} ${error.nextAction}` : error ? "操作未完成，请重试。" : null;
  const errorMessage = messageOf(statusQuery.error ?? update.error ?? test.error);
  const submit = (event: FormEvent) => {
    event.preventDefault();
    update.mutate(
      {
        revision: data.revision,
        mode,
        baseUrl: baseUrl.trim() || null,
        model: model.trim() || null,
        timeoutSeconds: Number(timeoutSeconds),
        apiKey: apiKey.trim() ? apiKey : null,
        clearApiKey: clearKey,
      },
      {
        onSuccess: () => {
          setApiKey("");
          setClearKey(false);
        },
      },
    );
  };

  return (
    <form className={styles.form} onSubmit={submit}>
      <div>
        <p className="eyebrow">ENGINEER AI · OPTIONAL</p>
        <h2>AI 模型</h2>
        <p>工程师 AI 只做解释、问答和待确认提案；未配置或暂时不可用时，画像、调教、策略、提醒与历史完全由内置算法继续工作。</p>
        <p>
           <Link to="/data?section=records&view=ai-records">查看本机对话与提案记录</Link>
        </p>
      </div>
      <div className={styles.aiGrid}>
        <label className={styles.field} htmlFor="ai-mode">
          <span>服务类型</span>
          <select id="ai-mode" value={mode} onChange={(event) => setMode(event.target.value as typeof mode)}>
            <option value="Unconnected">未连接</option>
            <option value="Local">本地模型</option>
            <option value="External">外部兼容接口</option>
          </select>
          <small>未连接时不出现可用聊天输入；配置只保存在主机。</small>
        </label>
        <label className={styles.field} htmlFor="ai-timeout">
          <span>超时（秒）</span>
          <input id="ai-timeout" type="number" min="1" max="120" value={timeoutSeconds} onChange={(event) => setTimeoutSeconds(event.target.value)} />
          <small>1～120 秒；超时不会自动无限重试。</small>
        </label>
        <label className={styles.field} htmlFor="ai-base-url">
          <span>兼容接口基础地址</span>
          <input id="ai-base-url" value={baseUrl} onChange={(event) => setBaseUrl(event.target.value)} placeholder="例如 http://127.0.0.1:11434/v1" disabled={mode === "Unconnected"} />
          <small>实际请求地址为“基础地址/chat/completions”。</small>
        </label>
        <label className={styles.field} htmlFor="ai-model">
          <span>模型名</span>
          <input id="ai-model" value={model} onChange={(event) => setModel(event.target.value)} placeholder="例如本地模型名" disabled={mode === "Unconnected"} />
          <small>模型名只显示，不作为密钥。</small>
        </label>
      </div>
      <label className={styles.field} htmlFor="ai-key">
        <span>API 密钥（只写不回显）</span>
        <input
          id="ai-key"
          type="password"
          autoComplete="new-password"
          value={apiKey}
          onChange={(event) => setApiKey(event.target.value)}
          placeholder={data.hasApiKey ? "已保存密钥；留空表示不修改" : "未保存密钥；兼容本地端点可留空"}
          disabled={mode === "Unconnected"}
        />
        <small>使用当前 Windows 用户 DPAPI 加密保存到 data/设置/ai-secret.dpapi；不写入日志、不写明文、不下发浏览器。</small>
      </label>
      <label className={styles.checkboxRow}>
        <input type="checkbox" checked={clearKey} onChange={(event) => setClearKey(event.target.checked)} disabled={!data.hasApiKey} />
        <span>
          <strong>清除已保存的密钥</strong>
          <small>若同时填写新密钥，新密钥优先；清除密钥不影响其他本地资料。</small>
        </span>
      </label>
      {mode === "External" && (
        <p className={styles.aiNote} role="note">连接外部 AI 服务时，完成当前问答所需的最小事实包会发送给该服务，并受其条款和隐私政策约束；不会默认上传全部历史或原始遥测。</p>
      )}
      {data.state === "Unavailable" && data.message && <p className={styles.formError} role="alert">{data.message}</p>}
      {errorMessage && <p className={styles.formError} role="alert">{errorMessage}</p>}
      {update.isSuccess && <p className="status-pill status-ok" role="status">AI 配置已保存；密钥不回显。</p>}
      {test.data && (
        <p className={test.data.success ? "status-pill status-ok" : styles.formError} role={test.data.success ? "status" : "alert"}>
          连接测试：{test.data.message}
        </p>
      )}
      <div className={styles.formActions}>
        <button type="submit" className="button button-primary" disabled={update.isPending}>
          {update.isPending ? "正在保存…" : "保存 AI 配置"}
        </button>
        <button
          type="button"
          className="button button-secondary"
          disabled={data.mode === "Unconnected" || test.isPending || update.isPending}
          onClick={() => test.mutate()}
        >
          {test.isPending ? "正在测试…" : "测试连接"}
        </button>
        <span className={styles.revision}>配置修订 {data.revision} · 当前状态 {data.state === "Available" ? "可用" : data.state === "Unavailable" ? "暂时不可用" : "未配置"}</span>
      </div>
    </form>
  );
}

export function ConnectionSettings({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const settingsQuery = useHostSettings(true);
  const update = useUpdateHostSettings(bootstrap);
  const restart = useRestartHost(bootstrap);
  const telemetry = useTelemetryStatus();
  const [defaultGame, setDefaultGame] = useState<GameTitle>("F1_25");
  const [autoSwitch, setAutoSwitch] = useState(true);
  const [webPort, setWebPort] = useState(8710);
  const [telemetryPort, setTelemetryPort] = useState(20777);
  const [racePlanThresholds, setRacePlanThresholds] = useState<RacePlanThresholds>({
    tyreAgeTolerance: 3,
    pitWindowMargin: 1,
    fuelReserveMarginKg: 0.5,
    paceDeviationMinSamples: 3,
    paceDeviationToleranceSeconds: 0.75,
    fuelMinSamples: 2,
    fuelSampleWindow: 5,
    fuelSampleMaxKgPerLap: 10,
  });
  const [message, setMessage] = useState<string | null>(null);

  const revision = settingsQuery.data?.revision;
  useEffect(() => {
    if (settingsQuery.data) {
      setDefaultGame(settingsQuery.data.defaultGame);
      setAutoSwitch(settingsQuery.data.autoSwitchToLive);
      setWebPort(settingsQuery.data.webPort);
      setTelemetryPort(settingsQuery.data.telemetryPort);
      setRacePlanThresholds(settingsQuery.data.racePlanThresholds);
    }
    // Only resync the form when the stored revision changes. A window-focus refetch that returns
    // the same revision must not overwrite inputs the host is still editing (for example after
    // choosing another default game but before pressing save).
  }, [revision]);

  if (settingsQuery.isLoading) {
    return <p role="status">正在读取主机设置…</p>;
  }
  if (settingsQuery.isError || !settingsQuery.data) {
    return (
      <p role="alert">
        无法读取主机设置。
        <button type="button" className="button button-secondary" onClick={() => void settingsQuery.refetch()}>
          重试
        </button>
      </p>
    );
  }

  const settings = settingsQuery.data;
  const actionError = update.error ?? restart.error;
  const errorMessage =
    actionError instanceof ApiRequestError
      ? `${actionError.message} ${actionError.nextAction}`
      : actionError
        ? "操作未完成，请重试。"
        : null;
  const payload = {
    revision: settings.revision,
    defaultGame,
    webPort,
    telemetryPort,
    listenScope: settings.listenScope,
    autoSwitchToLive: autoSwitch,
    lastReceiveEnabled: settings.lastReceiveEnabled,
    racePlanThresholds,
  };
  const receiving = telemetry.data?.receiving === true;
  const selectedSupport = gameSupport(bootstrap.telemetryGames, defaultGame);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setMessage(null);
    const webChanged = webPort !== settings.webPort;
    update.mutate(payload, {
      onSuccess: () =>
        setMessage(webChanged
          ? "设置已保存到主机数据目录；网页端口将在重启本机服务后生效。"
          : "设置已保存到主机数据目录。"),
    });
  };

  const saveAndRestart = async () => {
    setMessage(null);
    try {
      await update.mutateAsync(payload);
      await restart.mutateAsync();
      setMessage("设置已保存，本机服务正在重启；页面会短暂断开，新地址由主机重新打开。");
    } catch {
      // The mutation exposes the actionable error next to the buttons.
    }
  };

  return (
    <form className={styles.form} onSubmit={submit}>
      <div>
        <p className="eyebrow">GAME &amp; CONNECTION</p>
        <h2>游戏与连接</h2>
        <p>修改会立即写入本机设置。端口被占用或格式非法时会明确报错，不会静默切换到其他端口。</p>
      </div>

      <div className={styles.field}>
        <label htmlFor="default-game">默认游戏</label>
        <select
          id="default-game"
          aria-describedby="default-game-help"
          value={defaultGame}
          onChange={(event) => setDefaultGame(event.target.value as GameTitle)}
        >
          {bootstrap.telemetryGames.map((item) => (
            <option key={item.game} value={item.game}>
              {item.optionLabel}
            </option>
          ))}
        </select>
        <small id="default-game-help">
          {selectedSupport?.hint ?? "游戏能力由主机支持目录提供。"}
          顶部游戏切换在连接采集中管理；比赛进行中切换前会要求确认并封存当前场次。
        </small>
      </div>

      <div className={styles.portGrid}>
        <div>
          <label htmlFor="settings-web-port">网页访问端口（TCP）</label>
          <input
            id="settings-web-port"
            type="number"
            min={1}
            max={65535}
            step={1}
            value={webPort}
            onChange={(event) => setWebPort(Number(event.target.value))}
          />
        </div>
        <div>
          <label htmlFor="settings-telemetry-port">游戏数据端口（UDP）</label>
          <input
            id="settings-telemetry-port"
            type="number"
            min={1}
            max={65535}
            step={1}
            value={telemetryPort}
            onChange={(event) => setTelemetryPort(Number(event.target.value))}
          />
        </div>
        <div>
          <span>监听范围</span>
          <strong>{settings.listenScope === "Loopback" ? "仅本机" : "局域网"}</strong>
        </div>
      </div>
      <p className={styles.portHint}>
        默认网页 TCP 8710、游戏数据 UDP 20777。游戏数据端口在下次开始接收时使用；网页端口需要“保存并重启本机服务”后生效。接收进行中不能重启。
      </p>

      <label className={styles.checkboxRow}>
        <input type="checkbox" checked={autoSwitch} onChange={(event) => setAutoSwitch(event.target.checked)} />
        <span>
          <strong>冲刺赛或正赛开始时自动进入实时视图</strong>
          <small>只改变页面导航，不抢占系统焦点，也不会弹出全屏窗口。</small>
        </span>
      </label>

      <fieldset>
        <legend>实时计划阈值</legend>
        <p>默认值沿用工程初值；保存后应用于后续实时计划评估，不回溯改写既有版本。</p>
        <div className={styles.field}>
          <label htmlFor="plan-tyre-tolerance">轮胎年龄容差（圈）</label>
          <input
            id="plan-tyre-tolerance"
            type="number"
            min={0}
            max={20}
            step={1}
            value={racePlanThresholds.tyreAgeTolerance}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, tyreAgeTolerance: Number(event.target.value) })
            }
          />
          <small>轮胎实际年龄超过本段计划年龄多少圈时触发提前进站评估，0～20。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-pit-window-margin">进站窗口余量（圈）</label>
          <input
            id="plan-pit-window-margin"
            type="number"
            min={0}
            max={10}
            step={1}
            value={racePlanThresholds.pitWindowMargin}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, pitWindowMargin: Number(event.target.value) })
            }
          />
          <small>计划进站点前后各扩展多少圈作为人工窗口，0～10。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-fuel-reserve">燃油工程余量（kg）</label>
          <input
            id="plan-fuel-reserve"
            type="number"
            min={0}
            max={10}
            step={0.1}
            value={racePlanThresholds.fuelReserveMarginKg}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, fuelReserveMarginKg: Number(event.target.value) })
            }
          />
          <small>按实际样本中位数或计划油耗估算剩余需求时附加的余量，0～10 kg。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-pace-samples">节奏偏差最少有效圈数</label>
          <input
            id="plan-pace-samples"
            type="number"
            min={2}
            max={5}
            step={1}
            value={racePlanThresholds.paceDeviationMinSamples}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, paceDeviationMinSamples: Number(event.target.value) })
            }
          />
          <small>至少多少个有效圈参与节奏比较，2～5（遥测只保留最近 5 个）。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-pace-tolerance">节奏偏差阈值（秒/圈）</label>
          <input
            id="plan-pace-tolerance"
            type="number"
            min={0.05}
            max={10}
            step={0.05}
            value={racePlanThresholds.paceDeviationToleranceSeconds}
            onChange={(event) =>
              setRacePlanThresholds({
                ...racePlanThresholds,
                paceDeviationToleranceSeconds: Number(event.target.value),
              })
            }
          />
          <small>最近有效圈平均慢于保存基准圈速多少秒时提示节奏偏差，0.05～10 秒/圈。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-fuel-min-samples">实际油耗最少样本数</label>
          <input
            id="plan-fuel-min-samples"
            type="number"
            min={2}
            max={10}
            step={1}
            value={racePlanThresholds.fuelMinSamples}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, fuelMinSamples: Number(event.target.value) })
            }
          />
          <small>至少多少个实际单圈油耗样本才用中位数估算，2～10 且不能大于样本窗口。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-fuel-window">实际油耗样本窗口（最近圈数）</label>
          <input
            id="plan-fuel-window"
            type="number"
            min={2}
            max={10}
            step={1}
            value={racePlanThresholds.fuelSampleWindow}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, fuelSampleWindow: Number(event.target.value) })
            }
          />
          <small>遥测保留并参与中位数计算的最近完整圈样本数量，2～10。</small>
        </div>
        <div className={styles.field}>
          <label htmlFor="plan-fuel-max-kg">单圈实际油耗上限（kg/圈）</label>
          <input
            id="plan-fuel-max-kg"
            type="number"
            min={1}
            max={30}
            step={0.5}
            value={racePlanThresholds.fuelSampleMaxKgPerLap}
            onChange={(event) =>
              setRacePlanThresholds({ ...racePlanThresholds, fuelSampleMaxKgPerLap: Number(event.target.value) })
            }
          />
          <small>相邻圈燃油下降折算超过该值时视为异常并丢弃样本，1～30 kg/圈。</small>
        </div>
      </fieldset>

      {message && (
        <p className="status-pill status-ok" role="status">
          {message}
        </p>
      )}
      {errorMessage && (
        <p className={styles.formError} role="alert">
          {errorMessage}
        </p>
      )}
      <div className={styles.formActions}>
        <button type="submit" className="button button-primary" disabled={update.isPending || restart.isPending}>
          {update.isPending && !restart.isPending ? "正在保存…" : "保存设置"}
        </button>
        <button
          type="button"
          className="button button-secondary"
          onClick={() => void saveAndRestart()}
          disabled={update.isPending || restart.isPending || receiving}
        >
          {restart.isPending ? "正在重启服务…" : "保存并重启本机服务"}
        </button>
        {receiving && <span className={styles.revision}>接收进行中，请先停止接收再重启。</span>}
        <span className={styles.revision}>修订号 {settings.revision}</span>
      </div>
    </form>
  );
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }

  const units = ["KB", "MB", "GB"];
  let value = bytes / 1024;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit += 1;
  }
  return `${value.toFixed(1)} ${units[unit]}`;
}

export function DataSection({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const usage = useDataDirectoryInfo();
  const open = useOpenDataDirectory(bootstrap.csrfToken);
  const openError =
    open.error instanceof ApiRequestError
      ? `${open.error.message} ${open.error.nextAction}`
      : open.error
        ? "打开数据目录失败，请重试。"
        : null;
  return (
    <div className={styles.form}>
      <p className="eyebrow">HOST SETTINGS</p>
      <h2>数据与备份</h2>
      <p>
        所有业务资料保存在本机数据目录，不写入浏览器存储。占用统计为只读扫描；程序不提供自动备份或一键还原。
      </p>
      {usage.isLoading && <p>正在统计数据目录占用…</p>}
      {usage.isError && (
        <p className={styles.formError} role="alert">
          数据目录信息暂时无法读取。
          <button
            type="button"
            className="button button-secondary"
            onClick={() => void usage.refetch()}
          >
            重试
          </button>
        </p>
      )}
      {usage.data && (
        <>
          <dl className={styles.metaList}>
            <div>
              <dt>数据目录</dt>
              <dd className={styles.dataPath}>{usage.data.dataRoot}</dd>
            </div>
            <div>
              <dt>当前占用</dt>
              <dd>
                {formatBytes(usage.data.totalBytes)} · {usage.data.totalFiles} 个文件
              </dd>
            </div>
            <div>
              <dt>统计时间</dt>
              <dd>
                {new Date(usage.data.generatedAt).toLocaleString("zh-CN", { hour12: false })}
              </dd>
            </div>
            <div>
              <dt>备份方式</dt>
              <dd>关闭程序后复制整个 data 文件夹</dd>
            </div>
          </dl>
          {usage.data.diagnostics.length > 0 && (
            <p className={styles.formError} role="alert">
              占用统计不完整：{usage.data.diagnostics.join("；")}
            </p>
          )}
          {usage.data.directories.length > 0 && (
            <ul className={styles.usageList} aria-label="数据目录占用明细">
              {usage.data.directories.map((directory) => (
                <li key={directory.name}>
                  {directory.name}：{formatBytes(directory.bytes)} · {directory.files} 个文件
                </li>
              ))}
            </ul>
          )}
          <div className={styles.formActions}>
            <button
              type="button"
              className="button button-secondary"
              disabled={open.isPending}
              onClick={() => open.mutate()}
            >
              {open.isPending ? "正在请求…" : "打开数据目录"}
            </button>
            <button
              type="button"
              className="button button-secondary"
              disabled={usage.isFetching}
              onClick={() => void usage.refetch()}
            >
              {usage.isFetching ? "正在刷新…" : "刷新占用"}
            </button>
          </div>
          {open.isSuccess && (
            <p role="status">已请求系统文件管理器打开数据目录（{open.data.dataRoot}）。</p>
          )}
          {openError && (
            <p className={styles.formError} role="alert">
              {openError}
            </p>
          )}
        </>
      )}
      <section className={styles.toolNote} aria-label="备份与恢复说明">
        <h2>备份与恢复说明</h2>
        <ol className={styles.steps}>
          <li>从托盘菜单退出 PitWall，确认程序已停止，不要在写入过程中复制资料。</li>
          <li>
            将上方显示的整个 <code>data</code> 文件夹复制到另一个磁盘或位置作为备份；不要删除或覆盖唯一的现有副本。
          </li>
          <li>
            恢复时先退出 PitWall，将当前 <code>data</code> 文件夹另存为保险副本，再用备份的{" "}
            <code>data</code> 替换到同一位置。
          </li>
          <li>
            重新启动 PitWall，等待启动校验/迁移完成，再核对历史、方案、设置与未完成标记。
          </li>
          <li>
            AI 密钥使用当前 Windows 用户的 DPAPI 加密；换机或换用户可能无法解密，需要重填，不影响其他资料。
          </li>
        </ol>
        <p>
          PitWall 不提供自动备份或一键还原；不要只备份单个子目录，也不要在未确认备份可用前删除唯一现有副本。
        </p>
      </section>
    </div>
  );
}

export function PendingSection({
  title,
  description,
  status,
}: {
  title: string;
  description: string;
  status: string;
}) {
  return (
    <div className={styles.form}>
      <p className="eyebrow">HOST SETTINGS</p>
      <h2>{title}</h2>
      <p>{description}</p>
      <div className={styles.pendingBox}>
        <span className="status-pill status-neutral">{status}</span>
      </div>
    </div>
  );
}
