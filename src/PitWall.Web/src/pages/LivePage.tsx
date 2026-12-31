import { useState } from "react";
import { Link } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type { GameTelemetrySupportDto, TelemetryStatusDto } from "../api/contracts";
import { useHostSettings, useStartTelemetry, useStopTelemetry } from "../api/queries";
import { formatLapMs, formatTime, tyreLabel, weatherLabel } from "../telemetry/presentation";
import { TelemetryStatusPill, telemetryPill } from "../ui/TelemetryStatusPill";
import { RacePlanPanel } from "./RacePlanPanel";
import { RemindersPanel } from "./RemindersPanel";

export function LivePage({
  isHost,
  csrfToken,
  telemetry,
  telemetrySupport,
}: {
  isHost: boolean;
  csrfToken: string;
  telemetry: TelemetryStatusDto;
  telemetrySupport?: GameTelemetrySupportDto;
}) {
  const start = useStartTelemetry(csrfToken);
  const stop = useStopTelemetry(csrfToken);
  const settingsQuery = useHostSettings(isHost);
  const [confirmingStop, setConfirmingStop] = useState(false);
  const session = telemetry.session;
  const localPlan = telemetrySupport !== undefined && !telemetrySupport.liveTelemetryEnabled;
  const activeSession = Boolean(session?.hasActiveSession);
  const error = start.error ?? stop.error;
  const errorMessage =
    error instanceof ApiRequestError
      ? `${error.message} ${error.nextAction}`
      : error
        ? "接收操作未完成，请重试。"
        : null;

  const pill = telemetryPill(telemetry, telemetrySupport);
  const title = pill.text;
  const description = localPlan
    ? `${telemetrySupport?.hint ?? ""}${telemetry.receiving ? " 端口仍可监听；收到该游戏 UDP 数据时会明确拒绝，不形成有效帧、圈或场次。" : " 仍可将它保存为本地调优与策略使用的默认游戏。"}`
    : !telemetry.receiving
      ? "点击“开始接收”后，PitWall 会独占绑定本机 UDP 端口并等待游戏发送数据。它只接收，不向游戏发送任何控制。"
      : telemetry.connectionState === "Connected"
        ? "正在从游戏正常接口接收数据。实时数值只来自当前有效帧，推算和未知值不会标成游戏读数。"
        : telemetry.connectionState === "Interrupted"
          ? "超过 3 秒没有收到有效帧，页面显示冻结的最后状态。继续采集与场次都保留，恢复后按同一场次继续。"
          : "端口已开始监听，但还没有收到有效帧。请确认游戏内 UDP 遥测已开启，地址和端口与下面一致。";

  const settings = settingsQuery.data;
  const gameDataPort = settings?.telemetryPort ?? telemetry.port;
  const browserPort = window.location.port;
  const webAccess = settings
    ? `TCP ${settings.webPort}`
    : isHost
      ? settingsQuery.isLoading
        ? "正在读取…"
        : settingsQuery.isError
          ? "读取失败"
          : "未知"
      : browserPort !== ""
        ? `TCP ${browserPort}`
        : "当前访问地址";

  const launchStart = () => {
    stop.reset();
    start.mutate();
  };
  const confirmStop = () => {
    stop.mutate(undefined, { onSuccess: () => setConfirmingStop(false) });
  };
  const requestStop = () => {
    start.reset();
    if (activeSession) {
      setConfirmingStop(true);
    } else {
      confirmStop();
    }
  };

  const sessionTitle = session
    ? `${session.trackName} · ${session.sessionType}`
    : "当前没有进行中的场次";
  const sessionStateLabel = session?.complete
    ? "正常结束"
    : session?.hasActiveSession
      ? "进行中"
      : "已封存 · 未完成";
  const sessionStateClass = session?.complete
    ? "good"
    : session?.hasActiveSession
      ? "warn"
      : "neutral";
  const heroSub = session
    ? `${session.trackName} · ${session.sessionType} · 第 ${session.totalLaps > 0 ? `${session.currentLap} / ${session.totalLaps}` : "—"} 圈`
    : "尚未识别到有效场次；开始接收或查看连接状态后，这里会显示真实读数。";

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <span className="eyebrow">RACE ENGINEER · LIVE</span>
          <div className="page-title">
            <h1>实时工程师</h1>
            <span className={`chip ${telemetry.connectionState === "Connected" ? "green" : ""}`}>{title}</span>
          </div>
          <div className="page-sub">{heroSub}</div>
        </div>
        <div className="page-actions">
          {isHost ? (
            telemetry.receiving ? (
              <button type="button" className="btn" onClick={requestStop} disabled={stop.isPending}>
                {stop.isPending ? "正在停止…" : "停止接收"}
              </button>
            ) : (
              <button type="button" className="btn btn-primary" onClick={launchStart} disabled={start.isPending}>
                {start.isPending ? "正在绑定 UDP 端口…" : "开始接收"}
              </button>
            )
          ) : (
            <span className="chip">远端只读</span>
          )}
          <Link to="/data?section=connection" className="btn btn-ghost">
            连接设置
          </Link>
          <Link to="/plan" className="btn btn-ghost">
            比赛计划
          </Link>
        </div>
      </div>

      {telemetry.simulated && (
        <p className="notice warn" role="note">
          <strong>测试源数据</strong>：录制的场次会带 simulated 标记，不进入真实画像与正式统计。
        </p>
      )}

      <section className="card" aria-labelledby="live-connection-title">
        <div className="card-head">
          <div>
            <span className="eyebrow">CONNECTION</span>
            <h2 id="live-connection-title" style={{ marginTop: 4 }}>{title}</h2>
            <div className="sub">{description}</div>
          </div>
          <TelemetryStatusPill status={telemetry} support={telemetrySupport} />
        </div>
        <div className="card-body">
          <div className="grid-4" style={{ gap: 10 }}>
            <div className="stat">
              <span className="label">网页访问</span>
              <span className="value mono" style={{ fontSize: 17 }}>{webAccess}</span>
            </div>
            <div className="stat">
              <span className="label">游戏数据</span>
              <span className="value mono" style={{ fontSize: 17 }}>UDP {gameDataPort}</span>
            </div>
            <div className="stat">
              <span className="label">监听地址</span>
              <span className="value mono" style={{ fontSize: 17 }}>{telemetry.receiving ? telemetry.listenAddress : "尚未开始"}</span>
            </div>
            <div className="stat">
              <span className="label">最后有效数据</span>
              <span className="value mono" style={{ fontSize: 17 }}>{formatTime(telemetry.lastValidAt)}</span>
            </div>
          </div>

          <div className="row-between" style={{ marginTop: 14 }}>
            <span className="dim mono" style={{ fontSize: 10.5 }}>
              有效帧 {telemetry.acceptedFrames} · 坏包 {telemetry.rejectedFrames} · 队列丢弃 {telemetry.droppedFrames}
            </span>
            {!isHost && (
              <span className="dim" style={{ fontSize: 10.5 }}>开始或停止接收、修改端口与监听范围仅允许在主机上执行。</span>
            )}
          </div>

          {confirmingStop && (
            <div className="notice warn" role="alertdialog" aria-label="确认停止接收" style={{ marginTop: 12, display: "grid" }}>
              <p>
                当前有进行中的场次。停止接收会把本场封存为“未完成（手动停止）”，保留已提交的圈与事件，不会伪装成正常完赛。
              </p>
              <div className="row">
                <button type="button" className="btn btn-primary btn-sm" onClick={confirmStop} disabled={stop.isPending}>
                  {stop.isPending ? "正在封存…" : "确认停止并封存场次"}
                </button>
                <button type="button" className="btn btn-sm" onClick={() => setConfirmingStop(false)} disabled={stop.isPending}>
                  继续接收
                </button>
              </div>
            </div>
          )}

          {errorMessage && (
            <p className="notice bad" role="alert" style={{ marginTop: 12 }}>{errorMessage}</p>
          )}

          <div className={`notice ${telemetry.lastError ? "bad" : ""}`} style={{ marginTop: 12 }}>
            <strong>{telemetry.lastError ? "最近一次错误" : "连接排查"}</strong>
            <span>
              {telemetry.lastError ??
                `请确认游戏内遥测发送已开启，地址为本机，端口为 UDP ${telemetry.port}，并选择与 PitWall 相同的游戏。${!isHost ? " 连接设置只能在主机上修改。" : ""}`}
            </span>
          </div>
        </div>
      </section>

      <section className="card" aria-labelledby="live-session-title">
        <div className="card-head">
          <div>
            <span className="eyebrow">CURRENT STINT</span>
            <h2 id="live-session-title" style={{ marginTop: 4 }}>{sessionTitle}</h2>
            <div className="sub">
              {session
                ? `赛程 ${session.raceLength}。这里的数值直接取自游戏有效帧；没有提供的字段保持未知。`
                : "历史、逐圈数据、轮胎与计划只在收到真实游戏数据后产生；测试与回放数据不会混入这里。"}
            </div>
          </div>
          {session && <span className={`badge ${sessionStateClass}`}>{sessionStateLabel}</span>}
        </div>
        <div className="card-body">
          {session ? (
            <>
              <div className="grid-4" style={{ gap: 10 }}>
                <div className="stat">
                  <span className="label">当前圈 / 总圈数</span>
                  <span className="value mono" style={{ fontSize: 28 }}>
                    {session.totalLaps > 0 ? (
                      <>{session.currentLap}<small> / {session.totalLaps}</small></>
                    ) : "未知"}
                  </span>
                  <span className="hint">{session.raceLength} 赛程</span>
                </div>
                <div className="stat">
                  <span className="label">位置</span>
                  <span className="value mono" style={{ fontSize: 28, color: "var(--red-2)" }}>
                    {session.position ?? "未知"}
                  </span>
                  <span className="hint">来自当前有效帧</span>
                </div>
                <div className="stat">
                  <span className="label">最后圈 / 最快圈</span>
                  <span className="value mono" style={{ fontSize: 18 }}>{formatLapMs(session.lastLapMs)}</span>
                  <span className="hint">最快 {formatLapMs(session.bestLapMs)}</span>
                </div>
                <div className="stat">
                  <span className="label">轮胎 / 年龄 · 燃油</span>
                  <span className="value mono" style={{ fontSize: 17 }}>
                    {session.tyreCompound === null && !session.tyreCompoundName
                      ? "未知"
                      : `${session.tyreCompoundName ?? tyreLabel(session.tyreCompound)} · ${session.tyreAgeLaps ?? "未知"} 圈`}
                  </span>
                  <span className="hint">{session.fuelKg === null ? "燃油未知" : `${session.fuelKg.toFixed(1)} kg`}</span>
                </div>
              </div>
              <div className="data-list" style={{ marginTop: 12 }}>
                <div className="data-row">
                  <span className="k">天气 / 温度</span>
                  <span className="v">
                    {session.weather === null
                      ? "待识别"
                      : `${weatherLabel(session.weather)} · ${session.airTemperatureC ?? "未知"}°C / 赛道 ${session.trackTemperatureC ?? "未知"}°C`}
                  </span>
                </div>
              </div>
            </>
          ) : (
            <div className="empty" style={{ padding: "38px 18px" }}>
              <strong>当前没有进行中的场次</strong>
              <p>开始接收游戏数据后，当前圈、位置、圈速、轮胎与燃油会来自真实有效帧；没有数据时保持空状态。</p>
            </div>
          )}
        </div>
      </section>

      <section className="grid-4" style={{ gap: 10 }} aria-label="车辆状态面板预留">
        <div className="stat">
          <span className="label">速度 / 挡位 / RPM</span>
          <span className="value mono" style={{ fontSize: 22 }}>未提供</span>
          <span className="hint">G2 车辆状态面板尚未接入</span>
        </div>
        <div className="stat">
          <span className="label">油门 / 刹车</span>
          <span className="value mono" style={{ fontSize: 22 }}>未提供</span>
          <span className="hint">G2 车辆状态面板尚未接入</span>
        </div>
        <div className="stat">
          <span className="label">ERS</span>
          <span className="value mono" style={{ fontSize: 22 }}>未提供</span>
          <span className="hint">G2 车辆状态面板尚未接入</span>
        </div>
        <div className="stat">
          <span className="label">差距</span>
          <span className="value mono" style={{ fontSize: 22 }}>未提供</span>
          <span className="hint">G2 车辆状态面板尚未接入</span>
        </div>
      </section>

      <div className="split">
        <div className="stack">
          <div className="card">
            <div className="card-head">
              <div>
                <span className="eyebrow">TYRE &amp; FUEL ANALYSIS</span>
                <h2 style={{ marginTop: 4 }}>轮胎磨损与燃油分析</h2>
                <div className="sub">逐圈实测率、剩余圈数与完赛所需</div>
              </div>
              <span className="badge warn">G2 · 未接入</span>
            </div>
            <div className="card-body">
              <div className="empty" style={{ padding: "36px 16px" }}>
                <strong>还没有轮胎或燃油样本</strong>
                <p>G1 不提供逐圈磨损率、悬崖预测或燃油余量估计；G2 接入车辆状态与必要遥测字段后再显示真实分析，不用零值或示例曲线填充。</p>
              </div>
            </div>
          </div>

          <div className="card">
            <div className="card-head">
              <div>
                <span className="eyebrow">TELEMETRY TRACE</span>
                <h2 style={{ marginTop: 4 }}>遥测曲线</h2>
                <div className="sub">速度、油门、刹车与 DRS 的真实时间序列</div>
              </div>
              <span className="badge warn">G2 · 未接入</span>
            </div>
            <div className="card-body">
              <div className="empty" style={{ padding: "36px 16px" }}>
                <strong>遥测曲线尚未提供</strong>
                <p>当前只展示真实连接与场次摘要，不绘制模拟轨迹或全零曲线。</p>
              </div>
            </div>
          </div>
        </div>

        <div className="stack">
          <RemindersPanel csrfToken={csrfToken} />
          <RacePlanPanel csrfToken={csrfToken} />
        </div>
      </div>
    </div>
  );
}
