import { Link } from "react-router-dom";
import type {
  BootstrapResponse,
  GameTelemetrySupportDto,
  SessionHistoryItemDto,
  TelemetryStatusDto,
} from "../api/contracts";
import { useHistory } from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import { formatTime, gameOptionLabel, weatherLabel } from "../telemetry/presentation";
import { telemetryPill } from "../ui/TelemetryStatusPill";

const recordsHref = "/data?section=records&view=history";

function sessionConditions(session: TelemetryStatusDto["session"]): string {
  if (!session) return "待识别";
  if (session.weather === null && session.airTemperatureC === null && session.trackTemperatureC === null) {
    return "待识别";
  }
  const weather = session.weather === null ? "天气待识别" : weatherLabel(session.weather);
  const air = session.airTemperatureC === null ? "气温待识别" : `${session.airTemperatureC}°C`;
  const track =
    session.trackTemperatureC === null ? "赛道温度待识别" : `赛道 ${session.trackTemperatureC}°C`;
  return `${weather} · ${air} / ${track}`;
}

function historyStatusLabel(status: SessionHistoryItemDto["status"]): string {
  return status === "Ended" || status === "Archived"
    ? "正常结束"
    : status === "StoppedIncomplete"
      ? "手动停止 · 未完成"
      : status === "RecoveredIncomplete"
        ? "已恢复 · 未完成"
        : "进行中";
}

function dateTime(value: string): string {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "时间未知";
  return date.toLocaleString("zh-CN", {
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}

export function OverviewPage({
  bootstrap,
  telemetry,
  telemetrySupport,
}: {
  bootstrap: BootstrapResponse;
  telemetry: TelemetryStatusDto;
  telemetrySupport?: GameTelemetrySupportDto;
}) {
  const setup = usePreparationStore((state) => state.setup);
  const strategy = usePreparationStore((state) => state.strategy);
  const history = useHistory();
  const session = telemetry.session;
  const pill = telemetryPill(telemetry, telemetrySupport);
  const supportLabel =
    telemetrySupport?.optionLabel ?? gameOptionLabel(bootstrap.telemetryGames, telemetry.game);
  const localPlan = telemetrySupport !== undefined && !telemetrySupport.liveTelemetryEnabled;
  const connected = telemetry.receiving && telemetry.connectionState === "Connected" && !localPlan;
  const confirmed = bootstrap.confirmation.confirmed;

  const setupValue = !setup
    ? "待生成"
    : setup.savedCurrent
      ? setup.savedVersionNumber !== null
        ? `v${setup.savedVersionNumber}`
        : "已保存"
      : setup.savedVersionNumber !== null
        ? "预览已过期"
        : "未保存";
  const setupHint = setup
    ? `${setup.trackName.trim() || "未设置"} · ${setup.isWet ? "湿地" : "干地"} · ${
        setup.savedCurrent ? "当前输入已保存" : "当前输入尚未保存为版本"
      }`
    : "基于 F1 系列统一 21 项目录";

  const strategyValue = !strategy
    ? "待生成"
    : strategy.savedCurrent
      ? strategy.savedVersionNumber !== null
        ? `v${strategy.savedVersionNumber}`
        : "已保存"
      : strategy.savedVersionNumber !== null
        ? "预览已过期"
        : "未保存";
  const strategyHint = strategy
    ? `${strategy.trackName.trim() || "未设置"} · ${strategy.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · ${
        strategy.isWet ? "湿地" : "干地"
      }`
    : "尚未规划";

  const telemetryValue = pill.text;
  const telemetryHint = localPlan
    ? `${supportLabel} · 未启用实时遥测`
    : !telemetry.receiving
      ? "接收已停止"
      : telemetry.connectionState === "Connected"
        ? `最后有效数据 ${formatTime(telemetry.lastValidAt)}`
        : telemetry.connectionState === "Interrupted"
          ? "超过 3 秒未收到有效帧"
          : "端口已监听，尚无有效帧";

  const allSessions = history.data?.sessions ?? [];
  const orderedSessions = [...allSessions].sort((left, right) => {
    const leftTime = new Date(left.startedAt).getTime();
    const rightTime = new Date(right.startedAt).getTime();
    return (Number.isNaN(rightTime) ? 0 : rightTime) - (Number.isNaN(leftTime) ? 0 : leftTime);
  });
  const recentSessions = orderedSessions.slice(0, 4);

  const consistency =
    !setup || !strategy
      ? "尚未同时加载调教与计划"
      : setup.trackName === strategy.trackName && setup.isWet === strategy.isWet
        ? "调教与计划条件一致"
        : "调教与计划条件不一致";

  const tips: Array<{ text: string; action?: string; to?: string }> = [];
  if (localPlan) {
    tips.push({
      text: `${supportLabel} 未启用实时遥测；${telemetrySupport?.hint ?? "收到的 UDP 数据不会作为有效遥测解析。"}`,
      action: "查看实时页",
      to: "/live",
    });
  } else if (!telemetry.receiving) {
    tips.push({ text: "当前没有开始接收游戏数据；主机可在实时页开始接收，远端保持只读。", action: "打开实时页", to: "/live" });
  } else if (telemetry.connectionState === "Interrupted") {
    tips.push({ text: "超过 3 秒没有收到有效帧；继续采集与场次都会保留。", action: "查看实时页", to: "/live" });
  } else if (telemetry.connectionState !== "Connected") {
    tips.push({ text: "端口已监听但尚无有效帧；请确认游戏内 UDP 遥测已开启且地址、端口一致。", action: "查看实时页", to: "/live" });
  }
  if (!setup) {
    tips.push({ text: "尚未生成或保存调教输入；打开调教页填写并保存后会显示真实版本。", action: "去调教", to: "/setup" });
  } else if (!setup.savedCurrent) {
    tips.push({ text: "调教输入尚未保存为当前版本；当前摘要不会把未保存输入当成已保存方案。", action: "去调教", to: "/setup" });
  }
  if (!strategy) {
    tips.push({ text: "尚未规划比赛策略；确定赛程、风险偏好与进站输入后生成并保存。", action: "去计划", to: "/plan" });
  } else if (!strategy.savedCurrent) {
    tips.push({ text: "计划输入尚未保存为当前版本；当前摘要不会把未保存输入当成已保存策略。", action: "去计划", to: "/plan" });
  }
  if (history.isError) {
    tips.push({ text: "无法读取本机历史记录；可前往历史与复盘页重试。", action: "查看历史", to: recordsHref });
  }
  if (telemetry.lastError) {
    tips.push({ text: `最近一次连接错误：${telemetry.lastError}` });
  }
  if (tips.length === 0) {
    tips.push({
      text: "当前连接、调教与计划状态均来自真实接口和本次会话输入，没有待处理提示。",
      action: "查看实时",
      to: "/live",
    });
  }

  const heroTitle = session?.trackName?.trim() || "等待比赛数据";
  const heroSubtitle = session
    ? `${session.sessionType ?? "赛制待识别"} · ${session.raceLength ?? "赛程待识别"} · ${sessionConditions(session)}`
    : "当前没有有效场次；准备调教与计划后，可在实时页开始接收游戏数据。";

  return (
    <div className="page">
      <h1 className="sr-only">总览</h1>

      <section className="overview-hero" aria-label="当前比赛周末概览">
        <div className="hero-card">
          <span className="eyebrow">RACE OVERVIEW · {supportLabel}</span>
          <div className="hero-title">
            {heroTitle}
            <span>.</span>
          </div>
          <div className="hero-track">{heroSubtitle}</div>
          <div className="hero-meta" style={{ marginTop: 16 }}>
            <span>{supportLabel}</span>
            <span>天气 / 温度 {sessionConditions(session)}</span>
            <span>调教赛道 {setup?.trackName.trim() || "未设置"}</span>
            <span>使用须知 {confirmed ? "已确认" : "待确认"}</span>
          </div>
          <div className="hero-actions">
            <Link to="/setup" className="btn btn-primary">
              生成调教
            </Link>
            <Link to="/plan" className="btn">
              比赛计划
            </Link>
            <Link to="/live" className="btn btn-ghost">
              实时工程师
            </Link>
          </div>
        </div>

        <div className="quick-card">
          <div className="row-between">
            <div>
              <span className="eyebrow">Quick Start</span>
              <h2 style={{ marginTop: 4 }}>三步进入比赛周末</h2>
            </div>
            <span className="badge info">{supportLabel}</span>
          </div>
          <div className="quick-steps">
            <div className="quick-step">
              <span className="n">1</span>
              <div>
                <strong>定调教</strong>
                选择既有赛道与干湿条件，在当前 11 项基线上生成、保存、测试与校准本地调教。
              </div>
            </div>
            <div className="quick-step">
              <span className="n">2</span>
              <div>
                <strong>定计划</strong>
                确定赛制、赛程、风险偏好与进站输入，生成主/备选策略并保存版本。
              </div>
            </div>
            <div className="quick-step">
              <span className="n">3</span>
              <div>
                <strong>进比赛</strong>
                接 UDP 或查看连接状态；没有真实数据时保持待识别，不显示模拟读数。
              </div>
            </div>
          </div>
          <div className="row" style={{ marginTop: 14 }}>
            <Link to="/setup" className="btn btn-sm">
              打开调教台
            </Link>
            <Link to="/live" className="btn btn-sm btn-ghost">
              查看实时
            </Link>
          </div>
        </div>
      </section>

      {telemetry.simulated && (
        <p className="notice warn" role="note">
          测试源数据：当前遥测来自测试源，录制场次会带 simulated 标记，不进入真实画像与正式统计。
        </p>
      )}
      {!confirmed && (
        <p className="notice warn" role="note">
          使用须知尚未确认；首次免责声明未确认前不能进入主界面。
        </p>
      )}

      <section className="grid-4" aria-label="当前真实摘要">
        <div className="stat">
          <span className="label">当前调教</span>
          <span className="value mono">{setupValue}</span>
          <span className="hint">{setupHint}</span>
        </div>
        <div className="stat">
          <span className="label">比赛计划</span>
          <span className="value mono">{strategyValue}</span>
          <span className="hint">{strategyHint}</span>
        </div>
        <div className={`stat ${connected ? "green" : ""}`}>
          <span className="label">遥测</span>
          <span className="value mono">{telemetryValue}</span>
          <span className="hint">{telemetryHint}</span>
        </div>
        <div className="stat">
          <span className="label">实测记录</span>
          <span className="value mono">
            {history.data ? allSessions.length : "—"}
            <small>场</small>
          </span>
          <span className="hint">
            {history.isLoading
              ? "正在读取本机历史…"
              : history.isError
                ? "历史读取失败"
                : allSessions.length > 0
                  ? "来自本机历史接口"
                  : "尚无已保存的真实场次"}
          </span>
        </div>
      </section>

      <section className="split">
        <div className="stack">
          <div className="card">
            <div className="card-head">
              <div>
                <h2>调教快照</h2>
                <div className="sub">
                  {setup
                    ? `${setup.trackName.trim() || "赛道未设置"} · ${setup.isWet ? "湿地" : "干地"} · ${setup.savedCurrent ? "已保存" : "未保存"}`
                    : `${supportLabel} · F1 系列统一 21 项目录`}
                </div>
              </div>
              <Link to="/setup" className="btn btn-sm">
                进入调教台
              </Link>
            </div>
            <div className="card-body">
              {setup ? (
                <div className="grid-4" style={{ gap: 10 }}>
                  <div className="stat">
                    <span className="label">取向</span>
                    <span className="value mono" style={{ fontSize: 18 }}>
                      {setup.orientation === "Race" ? "正赛" : "排位"}
                    </span>
                    <span className="hint">{setup.trackName.trim() || "赛道未设置"}</span>
                  </div>
                  <div className="stat">
                    <span className="label">干湿条件</span>
                    <span className="value mono" style={{ fontSize: 18 }}>
                      {setup.isWet ? "湿地" : "干地"}
                    </span>
                    <span className="hint">{consistency}</span>
                  </div>
                  <div className="stat">
                    <span className="label">保存 / 版本</span>
                    <span className="value mono" style={{ fontSize: 18 }}>
                      {setup.savedVersionNumber !== null ? `v${setup.savedVersionNumber}` : "未保存"}
                    </span>
                    <span className="hint">{setup.savedCurrent ? "当前输入与已保存版本一致" : "当前输入尚未保存为版本"}</span>
                  </div>
                  <div className="stat">
                    <span className="label">同性能</span>
                    <span className="value mono" style={{ fontSize: 18 }}>
                      {setup.samePerformance === "Enabled" ? "开启" : setup.samePerformance === "Disabled" ? "关闭" : "未确认"}
                    </span>
                    <span className="hint">{setup.performanceLabel}</span>
                  </div>
                </div>
              ) : (
                <div className="empty" style={{ padding: "28px 16px" }}>
                  <strong>尚未加载调教输入</strong>
                  <p>打开调教页填写并保存后，这里会显示当前赛道、干湿、版本与同性能状态。</p>
                  <Link to="/setup" className="btn btn-primary btn-sm">
                    去调教
                  </Link>
                </div>
              )}
              <div className="notice" style={{ marginTop: 14 }}>
                F1 23 21 项目录与自动首推由后续门禁接入；本页当前只显示既有调教的真实状态，不填入样例值。
              </div>
            </div>
          </div>

          <div className="card">
            <div className="card-head">
              <div>
                <h2>工程师提示</h2>
                <div className="sub">根据当前连接、调教、计划与历史读取状态整理</div>
              </div>
              <span className="chip cyan">{tips.length} 条</span>
            </div>
            <div className="card-body stack-sm">
              {tips.map((tip, index) => (
                <div
                  key={`${index}-${tip.text}`}
                  className="row-between"
                  style={{ padding: "8px 0", borderBottom: "1px solid rgba(255,255,255,.035)" }}
                >
                  <div className="row" style={{ minWidth: 0 }}>
                    <span className="badge info" aria-hidden="true">
                      !
                    </span>
                    <span style={{ fontSize: 11.5, color: "var(--muted)" }}>{tip.text}</span>
                  </div>
                  {tip.to && tip.action && (
                    <Link to={tip.to} className="btn btn-ghost btn-sm">
                      {tip.action}
                    </Link>
                  )}
                </div>
              ))}
            </div>
          </div>
        </div>

        <div className="stack">
          <div className="card">
            <div className="card-head">
              <div>
                <h2>比赛计划</h2>
                <div className="sub">{strategy ? strategyHint : "尚未生成"}</div>
              </div>
              <span className={`badge ${strategy?.savedCurrent ? "good" : "info"}`}>
                {strategy ? (strategy.savedCurrent ? "已保存" : "未保存") : "待生成"}
              </span>
            </div>
            <div className="card-body">
              {strategy ? (
                <>
                  <div className="data-list">
                    <div className="data-row">
                      <span className="k">当前赛道与干湿</span>
                      <span className="v">
                        {strategy.trackName.trim() || "未设置"} · {strategy.isWet ? "湿地" : "干地"}
                      </span>
                    </div>
                    <div className="data-row">
                      <span className="k">赛制 / 总圈数</span>
                      <span className="v">
                        {strategy.raceKind === "Sprint" ? "冲刺赛" : "正赛"} · {strategy.totalLaps} 圈
                      </span>
                    </div>
                    <div className="data-row">
                      <span className="k">保存 / 版本</span>
                      <span className="v">
                        {strategy.savedVersionNumber !== null ? `v${strategy.savedVersionNumber}` : "未保存"}
                      </span>
                    </div>
                    <div className="data-row">
                      <span className="k">与调教条件</span>
                      <span className="v">{consistency}</span>
                    </div>
                  </div>
                  <Link to="/plan" className="btn btn-sm" style={{ marginTop: 12, width: "100%" }}>
                    查看完整计划
                  </Link>
                </>
              ) : (
                <div className="empty" style={{ padding: "28px 16px" }}>
                  <strong>还没有比赛计划</strong>
                  <p>确定赛程、风险偏好和进站输入，生成并保存主/备选方案。</p>
                  <Link to="/plan" className="btn btn-primary btn-sm">
                    去规划
                  </Link>
                </div>
              )}
            </div>
          </div>

          <div className="card">
            <div className="card-head">
              <div>
                <h2>最近记录</h2>
                <div className="sub">本机历史接口返回的真实场次</div>
              </div>
              <Link to={recordsHref} className="btn btn-sm btn-ghost">
                全部记录
              </Link>
            </div>
            <div className="card-body stack-sm">
              {history.isLoading && <div className="dim" style={{ fontSize: 11 }}>正在读取最近记录…</div>}
              {history.isError && (
                <div className="notice bad" role="alert">
                  无法读取最近记录；可在历史与复盘页重试。
                </div>
              )}
              {history.data && recentSessions.length === 0 && (
                <div className="empty" style={{ padding: "22px 14px" }}>
                  <strong>还没有实测记录</strong>
                  <p>完成一次真实场次后，已提交的圈与事件会出现在这里。</p>
                </div>
              )}
              {recentSessions.map((item) => (
                <div
                  key={item.id}
                  className="row-between"
                  style={{ gap: 8, padding: "6px 0", borderBottom: "1px solid rgba(255,255,255,.035)" }}
                >
                  <div style={{ minWidth: 0 }}>
                    <div style={{ fontSize: 11.5, color: "var(--text-2)", fontWeight: 600 }}>
                      {item.trackName} · {item.sessionType}
                    </div>
                    <div className="dim" style={{ fontSize: 10 }}>
                      {dateTime(item.startedAt)} · {historyStatusLabel(item.status)}
                      {item.simulated ? " · 测试源" : ""}
                    </div>
                  </div>
                  <span className="mono" style={{ fontSize: 11, color: "var(--muted)" }}>
                    {item.committedLapCount} 圈
                  </span>
                </div>
              ))}
            </div>
          </div>
        </div>
      </section>

      <section className="card pad" aria-label="更多入口">
        <div className="row-between">
          <div>
            <span className="eyebrow">MORE</span>
            <h2 style={{ marginTop: 4 }}>计划、记录与设置入口</h2>
          </div>
          <Link to="/help" className="btn btn-sm btn-ghost">
            声明与帮助
          </Link>
        </div>
        <div className="row" style={{ marginTop: 12 }}>
          <Link to="/plan?view=readiness" className="btn btn-sm">
            就绪检查
          </Link>
          <Link to={recordsHref} className="btn btn-sm">
            历史与复盘
          </Link>
          <Link to="/data?section=records&view=garage" className="btn btn-sm">
            车库与调教库
          </Link>
          <Link to="/data?section=records&view=profile" className="btn btn-sm">
            驾驶画像
          </Link>
          {bootstrap.isHost && (
            <>
              <Link to="/data?section=ai" className="btn btn-sm">
                AI 与语音
              </Link>
              <Link to="/data?section=backup" className="btn btn-sm">
                项目与备份
              </Link>
              <Link to="/data?section=connection" className="btn btn-sm">
                游戏与连接
              </Link>
              <Link to="/data?section=records&view=ai-records" className="btn btn-sm">
                对话与提案记录
              </Link>
            </>
          )}
        </div>
        {!bootstrap.isHost && (
          <p className="dim" style={{ fontSize: 11, marginTop: 10 }}>
            连接设置、AI 配置、备份与敏感操作仅允许在主机上执行；远端保持只读提示。
          </p>
        )}
      </section>
    </div>
  );
}
