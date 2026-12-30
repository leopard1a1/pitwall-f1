import { useState } from "react";
import { Link } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type { GameTelemetrySupportDto, TelemetryStatusDto } from "../api/contracts";
import { useStartTelemetry, useStopTelemetry } from "../api/queries";
import {
  formatLapMs,
  formatTime,
  tyreLabel,
  weatherLabel,
} from "../telemetry/presentation";
import { TelemetryStatusPill, telemetryPill } from "../ui/TelemetryStatusPill";
import { PageHeader } from "./PageHeader";
import { RemindersPanel } from "./RemindersPanel";
import { RacePlanPanel } from "./RacePlanPanel";
import styles from "./pages.module.css";

interface DashboardPageProps {
  isHost: boolean;
  csrfToken: string;
  telemetry: TelemetryStatusDto;
  telemetrySupport?: GameTelemetrySupportDto;
}

export function DashboardPage({ isHost, csrfToken, telemetry, telemetrySupport }: DashboardPageProps) {
  const start = useStartTelemetry(csrfToken);
  const stop = useStopTelemetry(csrfToken);
  const [confirmingStop, setConfirmingStop] = useState(false);
  const session = telemetry.session;
  const localPlan = telemetrySupport !== undefined && !telemetrySupport.liveTelemetryEnabled;
  const pill = telemetryPill(telemetry, telemetrySupport);
  const activeSession = Boolean(session?.hasActiveSession);
  const error = start.error ?? stop.error;
  const errorMessage =
    error instanceof ApiRequestError
      ? `${error.message} ${error.nextAction}`
      : error
        ? "接收操作未完成，请重试。"
        : null;

  const title = localPlan
    ? `${telemetrySupport!.optionLabel} · 未启用实时遥测`
    : !telemetry.receiving
      ? "尚未开始接收"
      : telemetry.connectionState === "Connected"
        ? "正常接收"
        : telemetry.connectionState === "Interrupted"
          ? "数据中断"
          : "等待游戏数据";
  const description = localPlan
    ? `${telemetrySupport!.hint}${telemetry.receiving ? " 端口仍可监听；收到该游戏 UDP 数据时会明确拒绝，不形成有效帧、圈或场次。" : " 仍可将它保存为本地调优与策略使用的默认游戏。"}`
    : !telemetry.receiving
      ? "点击“开始接收”后，PitWall 会独占绑定本机 UDP 端口并等待游戏发送数据。它只接收，不向游戏发送任何控制。"
      : telemetry.connectionState === "Connected"
        ? "正在从游戏正常接口接收数据。实时数值只来自当前有效帧，推算和未知值不会标成游戏读数。"
        : telemetry.connectionState === "Interrupted"
          ? "超过 3 秒没有收到有效帧，页面显示冻结的最后状态。继续采集与场次都保留，恢复后按同一场次继续。"
          : "端口已开始监听，但还没有收到有效帧。请确认游戏内 UDP 遥测已开启，地址和端口与下面一致。";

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

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="RACE CONTROL"
        title="驾驶台"
        description="查看连接、当前场次与下一步操作。PitWall 只通过游戏正常 UDP 接口接收数据，不读取内存、不向游戏发送控制。"
        actions={
          <Link to="/prepare" className="button button-primary">
            进入备战
          </Link>
        }
      />

      {telemetry.simulated && (
        <div className="status-pill status-warning" role="note">
          测试源数据：录制的场次会带 simulated 标记，不进入真实画像与正式统计。
        </div>
      )}

      <RemindersPanel csrfToken={csrfToken} />
      <RacePlanPanel csrfToken={csrfToken} />

      <div className={styles.dashboardGrid}>
        <section className={`surface ${styles.statusHero}`} aria-labelledby="connection-title">
          <div className={styles.statusHeroTop}>
            <div>
              <p className="eyebrow">CONNECTION</p>
              <h2 id="connection-title">{title}</h2>
              <p>{description}</p>
            </div>
            <TelemetryStatusPill status={telemetry} support={telemetrySupport} />
          </div>
          <dl className={styles.connectionFacts}>
            <div>
              <dt>网页访问</dt>
              <dd>TCP 8710</dd>
            </div>
            <div>
              <dt>游戏数据</dt>
              <dd>UDP {telemetry.port || 20777}</dd>
            </div>
            <div>
              <dt>监听地址</dt>
              <dd>{telemetry.receiving ? telemetry.listenAddress : "尚未开始"}</dd>
            </div>
            <div>
              <dt>最后有效数据</dt>
              <dd>{formatTime(telemetry.lastValidAt)}</dd>
            </div>
          </dl>

          {!confirmingStop && (
            <div className={styles.telemetryControls}>
              {isHost ? (
                telemetry.receiving ? (
                  <button
                    type="button"
                    className="button button-secondary"
                    onClick={requestStop}
                    disabled={stop.isPending}
                  >
                    {stop.isPending ? "正在停止…" : "停止接收"}
                  </button>
                ) : (
                  <button
                    type="button"
                    className="button button-primary"
                    onClick={launchStart}
                    disabled={start.isPending}
                  >
                    {start.isPending ? "正在绑定 UDP 端口…" : "开始接收"}
                  </button>
                )
              ) : (
                <p>开始或停止接收、修改端口与监听范围仅允许在主机上执行。</p>
              )}
              <span className={styles.frameCounters}>
                有效帧 {telemetry.acceptedFrames} · 坏包 {telemetry.rejectedFrames} · 队列丢弃 {telemetry.droppedFrames}
              </span>
            </div>
          )}

          {confirmingStop && (
            <div className={styles.stopConfirm} role="alertdialog" aria-label="确认停止接收">
              <p>
                当前有进行中的场次。停止接收会把本场封存为“未完成（手动停止）”，保留已提交的圈与事件，不会伪装成正常完赛。
              </p>
              <div className={styles.stopConfirmActions}>
                <button type="button" className="button button-primary" onClick={confirmStop} disabled={stop.isPending}>
                  {stop.isPending ? "正在封存…" : "确认停止并封存场次"}
                </button>
                <button
                  type="button"
                  className="button button-secondary"
                  onClick={() => setConfirmingStop(false)}
                  disabled={stop.isPending}
                >
                  继续接收
                </button>
              </div>
            </div>
          )}

          {errorMessage && (
            <p className={styles.formError} role="alert">
              {errorMessage}
            </p>
          )}

          <div className={styles.inlineNotice}>
            <strong>{telemetry.lastError ? "最近一次错误" : "连接排查"}</strong>
            <span>
              {telemetry.lastError ??
                `请确认游戏内遥测发送已开启，地址为本机，端口为 UDP ${telemetry.port || 20777}，并选择与 PitWall 相同的游戏。${!isHost ? " 连接设置只能在主机上修改。" : ""}`}
            </span>
          </div>
        </section>

        <section className={`surface ${styles.readyCard}`} aria-labelledby="next-title">
          <p className="eyebrow">NEXT</p>
          <h2 id="next-title">先去备战</h2>
          <p>确认赛道与天气、车辆性能、调教和比赛策略。输入不完整时不会生成虚构的精确建议。</p>
          <Link to="/prepare" className="button button-primary">
            打开备战五步
          </Link>
          <span className={styles.readyMeta}>尚未保存就绪方案</span>
        </section>
      </div>

      <section className={styles.sectionBlock} aria-labelledby="get-started-title">
        <div className={styles.sectionHeading}>
          <div>
            <p className="eyebrow">GET STARTED</p>
            <h2 id="get-started-title">三步开始</h2>
          </div>
        </div>
        <ol className={styles.steps}>
          <li className={styles.stepDone}>
            <span className={styles.stepNumber}>01</span>
            <div>
              <h3>确认使用须知</h3>
              <p>免责声明已在本机确认。它只保存在本机数据目录，不依赖浏览器存储。</p>
            </div>
            <span className="status-pill status-ok">已完成</span>
          </li>
          <li>
            <span className={styles.stepNumber}>02</span>
            <div>
              <h3>准备比赛方案</h3>
              <p>未确认同性能、缺少车辆性能或倍率样本时，系统会说明缺口，而不会自动代选。</p>
            </div>
            <Link to="/prepare" className="button button-secondary">
              备战
            </Link>
          </li>
          <li className={telemetry.connectionState === "Connected" ? styles.stepDone : undefined}>
            <span className={styles.stepNumber}>03</span>
            <div>
              <h3>让游戏发送 UDP 数据</h3>
              <p>游戏正常进入冲刺赛或正赛后会开始形成场次；没有真实数据时不会出现模拟读数。</p>
            </div>
            <span className={pill.className}>{pill.text}</span>
          </li>
        </ol>
      </section>

      {session ? (
        <section className={`surface ${styles.sessionCard}`} aria-labelledby="session-title">
          <div className={styles.sessionHeader}>
            <div>
              <p className="eyebrow">SESSION</p>
              <h2 id="session-title">
                {session.trackName} · {session.sessionType}
              </h2>
              <p>赛程 {session.raceLength}。这里的数值直接取自游戏有效帧；没有提供的字段保持未知。</p>
            </div>
            <span
              className={`status-pill ${
                session.complete ? "status-ok" : session.hasActiveSession ? "status-warning" : "status-neutral"
              }`}
            >
              {session.complete ? "正常结束" : session.hasActiveSession ? "进行中" : "已封存 · 未完成"}
            </span>
          </div>
          <dl className={styles.sessionFacts}>
            <div>
              <dt>圈数</dt>
              <dd>{session.totalLaps > 0 ? `${session.currentLap} / ${session.totalLaps}` : "未知"}</dd>
            </div>
            <div>
              <dt>位置</dt>
              <dd>{session.position ?? "未知"}</dd>
            </div>
            <div>
              <dt>最后圈</dt>
              <dd>{formatLapMs(session.lastLapMs)}</dd>
            </div>
            <div>
              <dt>最快圈</dt>
              <dd>{formatLapMs(session.bestLapMs)}</dd>
            </div>
            <div>
              <dt>轮胎 / 年龄</dt>
              <dd>
                {session.tyreCompound === null && !session.tyreCompoundName
                  ? "未知"
                  : `${session.tyreCompoundName ?? tyreLabel(session.tyreCompound)} · ${session.tyreAgeLaps ?? "未知"} 圈`}
              </dd>
            </div>
            <div>
              <dt>燃油</dt>
              <dd>{session.fuelKg === null ? "未知" : `${session.fuelKg.toFixed(1)} kg`}</dd>
            </div>
            <div>
              <dt>天气 / 温度</dt>
              <dd>
                {session.weather === null
                  ? "待识别"
                  : `${weatherLabel(session.weather)} · ${session.airTemperatureC ?? "未知"}°C / 赛道 ${
                      session.trackTemperatureC ?? "未知"
                    }°C`}
              </dd>
            </div>
          </dl>
        </section>
      ) : (
        <section className={`surface ${styles.emptyState}`} aria-labelledby="session-empty-title">
          <div className={styles.emptyIcon} aria-hidden="true">
            00
          </div>
          <div>
            <h2 id="session-empty-title">当前没有进行中的场次</h2>
            <p>历史、逐圈数据、轮胎与计划只在收到真实游戏数据后产生；测试与回放数据不会混入这里。</p>
          </div>
        </section>
      )}
    </div>
  );
}
