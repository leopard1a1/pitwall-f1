import { useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { ApiRequestError } from "../api/client";
import type { CreatePerformanceSnapshotRequest, GameTitle, PerformanceSnapshotDto } from "../api/contracts";
import {
  useCopySetup,
  useDeleteSetupVersion,
  usePerformanceHistory,
  useSavePerformance,
  useSetupHistory,
} from "../api/queries";
import styles from "./GaragePanels.module.css";
import { useTrackContext } from "../state/trackContext";
import { TrackSelector } from "../ui/TrackSelector";

function optionalNumber(value: string): number | null {
  const trimmed = value.trim();
  if (!trimmed) return null;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : Number.NaN;
}

function messageOf(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function shortId(id: string): string {
  return id.length > 12 ? `${id.slice(0, 4)}…${id.slice(-6)}` : id;
}

export function PerformancePanel({ csrfToken, game }: { csrfToken: string; game: GameTitle }) {
  const [season, setSeason] = useState("2026");
  const [team, setTeam] = useState("");
  const [round, setRound] = useState("1");
  const [aero, setAero] = useState("");
  const [chassis, setChassis] = useState("");
  const [power, setPower] = useState("");
  const [reliability, setReliability] = useState("");
  const [overall, setOverall] = useState("");
  const [locks, setLocks] = useState<Record<string, boolean>>({});
  const query = usePerformanceHistory(game, season.trim(), team.trim());
  const save = useSavePerformance(csrfToken, game, season.trim(), team.trim());
  const history = query.data?.snapshots ?? [];
  const latest = history[history.length - 1];
  const errorMessage = messageOf(query.error ?? save.error);

  const fillFromLatest = () => {
    if (!latest) return;
    setSeason(latest.season);
    setTeam(latest.team);
    setRound(String(latest.round + 1));
    setAero(latest.aerodynamics?.toString() ?? "");
    setChassis(latest.chassis?.toString() ?? "");
    setPower(latest.powerUnit?.toString() ?? "");
    setReliability(latest.reliability?.toString() ?? "");
    setOverall(latest.overall?.toString() ?? "");
    setLocks(Object.fromEntries(latest.lockedFields.map((field) => [field, true])));
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.reset();
    const request: CreatePerformanceSnapshotRequest = {
      game,
      season: season.trim(),
      team: team.trim(),
      aerodynamics: optionalNumber(aero),
      chassis: optionalNumber(chassis),
      powerUnit: optionalNumber(power),
      reliability: optionalNumber(reliability),
      overall: optionalNumber(overall),
      round: Number(round),
      lockedFields: Object.entries(locks).filter(([, locked]) => locked).map(([field]) => field),
      previousSnapshotId: null,
    };
    save.mutate(request);
  };

  return (
    <section className={`surface ${styles.panel}`} aria-labelledby="performance-panel-title">
      <div>
        <p className="eyebrow">HOST / REMOTE NON-DESTRUCTIVE</p>
        <h2 id="performance-panel-title">车队性能快照</h2>
        <p>默认手动录入；缺失项保持“未知”，为空不要填 0。每次保存都追加新版本并保留上一轮，手动锁定随快照保存。</p>
      </div>

      <form className={styles.form} onSubmit={submit}>
        <div className={styles.grid}>
          <label htmlFor="perf-season">赛季<input id="perf-season" value={season} onChange={(event) => setSeason(event.target.value)} /></label>
          <label htmlFor="perf-team">车队（含玩家车队）<input id="perf-team" value={team} onChange={(event) => setTeam(event.target.value)} placeholder="例如：玩家车队" /></label>
          <label htmlFor="perf-round">轮次<input id="perf-round" type="number" min="0" value={round} onChange={(event) => setRound(event.target.value)} /></label>
          <label htmlFor="perf-aero">空气动力<input id="perf-aero" inputMode="decimal" value={aero} onChange={(event) => setAero(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="perf-chassis">底盘<input id="perf-chassis" inputMode="decimal" value={chassis} onChange={(event) => setChassis(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="perf-power">动力单元<input id="perf-power" inputMode="decimal" value={power} onChange={(event) => setPower(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="perf-reliability">耐用性<input id="perf-reliability" inputMode="decimal" value={reliability} onChange={(event) => setReliability(event.target.value)} placeholder="未知" /></label>
          <label htmlFor="perf-overall">综合性能（可选）<input id="perf-overall" inputMode="decimal" value={overall} onChange={(event) => setOverall(event.target.value)} placeholder="未知" /></label>
        </div>
        <fieldset className={styles.locks}>
          <legend>手动锁定分项</legend>
          {[
            ["Aerodynamics", "空气动力"],
            ["Chassis", "底盘"],
            ["PowerUnit", "动力单元"],
            ["Reliability", "耐用性"],
          ].map(([field, label]) => (
            <label key={field}>
              <input
                type="checkbox"
                checked={Boolean(locks[field])}
                onChange={(event) => setLocks((current) => ({ ...current, [field]: event.target.checked }))}
              />
              锁定{label}
            </label>
          ))}
        </fieldset>
        {errorMessage && <p className={styles.error} role="alert">{errorMessage}</p>}
        {save.isSuccess && save.data && (
          <p className="status-pill status-ok" role="status">
            已保存 {save.data.team} v{save.data.versionNumber} · 未修改旧快照
          </p>
        )}
        <div className={styles.actions}>
          <button type="submit" className="button button-primary" disabled={save.isPending || !team.trim() || !season.trim()}>
            {save.isPending ? "正在保存…" : "保存为新性能快照"}
          </button>
          <button type="button" className="button button-secondary" onClick={fillFromLatest} disabled={!latest}>
            带入最近一轮（研发更新）
          </button>
          {query.isFetching && <span className={styles.hint}>正在读取历史…</span>}
        </div>
      </form>

      {team.trim() && (
        <div className={styles.historyBlock}>
          <h3>历史快照 · {team.trim()} / {season.trim()}</h3>
          {history.length === 0 ? (
            <p className={styles.hint}>尚未录入该车队的车辆性能。所有分项保持未知，直到你保存。</p>
          ) : (
            <div className={styles.tableWrap}>
              <table>
                <caption>性能快照历史（旧版本不可修改）</caption>
                <thead>
                  <tr><th>版本</th><th>轮次</th><th>气动</th><th>底盘</th><th>动力</th><th>耐用</th><th>综合</th><th>来源 / 锁</th></tr>
                </thead>
                <tbody>
                  {[...history].reverse().map((snapshot: PerformanceSnapshotDto) => (
                    <tr key={snapshot.id}>
                      <th scope="row">v{snapshot.versionNumber}</th>
                      <td>{snapshot.round}</td>
                      <td>{snapshot.aerodynamics ?? "未知"}</td>
                      <td>{snapshot.chassis ?? "未知"}</td>
                      <td>{snapshot.powerUnit ?? "未知"}</td>
                      <td>{snapshot.reliability ?? "未知"}</td>
                      <td>{snapshot.overall ?? "未知"}</td>
                      <td>手动{snapshot.lockedFields.length > 0 ? ` · 锁 ${snapshot.lockedFields.join(", ")}` : ""}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}
    </section>
  );
}

export function SetupLibraryPanel({
  isHost,
  csrfToken,
  game,
}: {
  isHost: boolean;
  csrfToken: string;
  game: GameTitle;
}) {
  const trackContext = useTrackContext(game);
  const trackName = trackContext.trackName ?? "";
  const query = useSetupHistory(game, trackName);
  const copy = useCopySetup(csrfToken, game, trackName);
  const remove = useDeleteSetupVersion(csrfToken, game, trackName);
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const versions = query.data?.versions ?? [];
  const diagnostics = query.data?.diagnostics ?? [];
  const latestByChain = new Map<string, number>();
  for (const version of versions) {
    latestByChain.set(
      version.setupId,
      Math.max(latestByChain.get(version.setupId) ?? 0, version.versionNumber),
    );
  }
  const ordered = [...versions].sort(
    (left, right) =>
      right.createdAt.localeCompare(left.createdAt) ||
      right.versionNumber - left.versionNumber,
  );
  const mutationError = messageOf(query.error ?? copy.error ?? remove.error);

  const copyVersion = (version: (typeof versions)[number]) => {
    setNotice(null);
    copy.mutate(version.id, {
      onSuccess: (created) => {
        setNotice(
          `已复制为新方案 ${shortId(created.setupId)} · v${created.versionNumber}（父版本 ${shortId(version.id)}）；原方案 v${version.versionNumber} 未修改。`,
        );
      },
    });
  };

  const deleteVersion = (version: (typeof versions)[number]) => {
    setNotice(null);
    remove.mutate(version.id, {
      onSuccess: (deleted) => {
        setConfirmingId(null);
        setNotice(
          `已删除旧版本 v${deleted.versionNumber}；当前版本仍保留，删除已写入诊断日志。`,
        );
      },
    });
  };

  return (
    <section className={`surface ${styles.panel}`} aria-labelledby="setup-library-title">
      <div className={styles.headerRow}>
        <div>
          <p className="eyebrow">SETUP LIBRARY</p>
          <h2 id="setup-library-title">调教库</h2>
          <p>
            已保存的调教版本按时间倒序显示。复制为新方案会创建新调教链（新 ID、v1）并保留父版本引用；
            删除仅主机可执行且需页内确认，最新版本受保护。历史版本不会被原地覆盖。
          </p>
        </div>
        <TrackSelector
          id="library-track"
          game={game}
          trackName={trackContext.trackName}
          tracks={trackContext.tracks}
          label="赛道"
          labelClassName={styles.trackSelect}
          onChange={(next) => {
            trackContext.setTrackName(next);
            setConfirmingId(null);
            setNotice(null);
          }}
        />
      </div>
      {!isHost && (
        <p className={styles.hint}>当前设备只读：可复制为新方案，不能删除旧版本（仅主机）。</p>
      )}
      {query.isLoading && <p className={styles.hint}>正在读取调教库…</p>}
      {mutationError && <p className={styles.error} role="alert">{mutationError}</p>}
      {notice && (
        <p className="status-pill status-ok" role="status">
          {notice}
        </p>
      )}
      {diagnostics.length > 0 && (
        <p className={styles.hint}>调教存储诊断：{diagnostics.join("；")}</p>
      )}
      {!query.isLoading && versions.length === 0 && (
        <p className={styles.hint}>
          该赛道还没有保存的调教版本。请到<Link to="/setup">“调教”</Link>生成并保存。
        </p>
      )}
      {versions.length > 0 && (
        <div className={styles.tableWrap}>
          <table>
            <caption>调教版本历史（旧版本不可修改）</caption>
            <thead>
              <tr>
                <th>方案 / 版本</th><th>状态</th><th>创建时间</th><th>取向 / 天气</th><th>同性能</th>
                <th>依据 / 免责声明</th><th>操作</th>
              </tr>
            </thead>
            <tbody>
              {ordered.map((version) => {
                const latest = latestByChain.get(version.setupId) === version.versionNumber;
                const isConfirming = confirmingId === version.id;
                return (
                  <tr
                    key={version.id}
                    aria-label={`调教版本 v${version.versionNumber} · ${version.id}`}
                  >
                    <th scope="row">{shortId(version.setupId)} · v{version.versionNumber}</th>
                    <td>{latest ? "当前版本 · 受保护" : "旧版本"}</td>
                    <td>{new Date(version.createdAt).toLocaleString("zh-CN")}</td>
                    <td>{version.orientation === "Race" ? "正赛" : "排位"} · {version.isWet ? "湿地" : "干地"}</td>
                    <td>{version.samePerformance === "Enabled" ? "开启（不入算）" : version.samePerformance === "Disabled" ? "关闭" : "未确认"}</td>
                    <td>{version.catalogVersion}<br /><small>{version.disclaimer}</small></td>
                    <td>
                      <div className={styles.actions}>
                        <button
                          type="button"
                          className="button button-secondary"
                          onClick={() => copyVersion(version)}
                          disabled={copy.isPending}
                        >
                          复制为新方案
                        </button>
                        {!latest && isHost && !isConfirming && (
                          <button
                            type="button"
                            className="button button-secondary"
                            onClick={() => {
                              setNotice(null);
                              setConfirmingId(version.id);
                            }}
                          >
                            删除旧版本
                          </button>
                        )}
                        {!latest && isHost && isConfirming && (
                          <div role="group" aria-label={`确认删除调教版本 v${version.versionNumber}`}>
                            <p>
                              确认删除旧版本 v{version.versionNumber}？删除后不可恢复；当前版本 v
                              {latestByChain.get(version.setupId)} 仍保留。
                            </p>
                            <div className={styles.actions}>
                              <button
                                type="button"
                                className="button button-primary"
                                onClick={() => deleteVersion(version)}
                                disabled={remove.isPending}
                              >
                                确认删除
                              </button>
                              <button
                                type="button"
                                className="button button-secondary"
                                onClick={() => setConfirmingId(null)}
                                disabled={remove.isPending}
                              >
                                取消
                              </button>
                            </div>
                          </div>
                        )}
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
