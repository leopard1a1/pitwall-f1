import { useState } from "react";
import { ApiRequestError } from "../api/client";
import type { StrategyVersionDto } from "../api/contracts";
import {
  useCopyStrategy,
  useDeleteStrategyVersion,
  useStrategyHistory,
} from "../api/queries";
import styles from "./GaragePanels.module.css";

const trackOptions = [
  "巴林国际赛道",
  "上海国际赛车场",
  "银石",
  "蒙扎",
  "新加坡滨海湾",
  "未收录测试赛道",
];

function shortId(id: string): string {
  return id.length > 12 ? `${id.slice(0, 4)}…${id.slice(-6)}` : id;
}

function errorText(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function raceLabel(version: StrategyVersionDto): string {
  const kind = version.raceKind === "Sprint" ? "冲刺赛" : "正赛";
  const length =
    version.raceLength === "FiveLaps"
      ? "5 圈"
      : version.raceLength === "Percent25"
        ? "25%"
        : version.raceLength === "Percent50"
          ? "50%"
          : "100%";
  return `${kind} · ${length} · ${version.isWet ? "湿地" : "干地"}`;
}

export function StrategyLibraryPanel({
  isHost,
  csrfToken,
}: {
  isHost: boolean;
  csrfToken: string;
}) {
  const [trackName, setTrackName] = useState("巴林国际赛道");
  const query = useStrategyHistory("F1_25", trackName);
  const copy = useCopyStrategy(csrfToken, "F1_25", trackName);
  const remove = useDeleteStrategyVersion(csrfToken, "F1_25", trackName);
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const versions = query.data?.versions ?? [];
  const diagnostics = query.data?.diagnostics ?? [];
  const latestByChain = new Map<string, number>();
  for (const version of versions) {
    latestByChain.set(
      version.strategyId,
      Math.max(latestByChain.get(version.strategyId) ?? 0, version.versionNumber),
    );
  }
  const ordered = [...versions].sort(
    (left, right) =>
      right.createdAt.localeCompare(left.createdAt) ||
      right.versionNumber - left.versionNumber,
  );
  const mutationError = errorText(query.error ?? copy.error ?? remove.error);

  const copyVersion = (version: StrategyVersionDto) => {
    setNotice(null);
    copy.mutate(version.id, {
      onSuccess: (created) => {
        setNotice(
          `已复制为新方案 ${shortId(created.strategyId)} · v${created.versionNumber}（父版本 ${shortId(version.id)}）；原方案 v${version.versionNumber} 未修改。`,
        );
      },
    });
  };

  const deleteVersion = (version: StrategyVersionDto) => {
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
    <section className={`surface ${styles.panel}`} aria-labelledby="strategy-library-title">
      <div className={styles.headerRow}>
        <div>
          <p className="eyebrow">STRATEGY LIBRARY</p>
          <h2 id="strategy-library-title">策略库</h2>
          <p>
            复制为新方案会创建新策略链（新 ID、v1）并保留父版本引用；旧版本只能另存，不能原地覆盖。
            删除仅主机可执行且需页内确认，最新版本受保护。历史版本不会被原地覆盖。
          </p>
        </div>
        <label htmlFor="strategy-library-track" className={styles.trackSelect}>
          赛道
          <select
            id="strategy-library-track"
            value={trackName}
            onChange={(event) => {
              setTrackName(event.target.value);
              setConfirmingId(null);
              setNotice(null);
            }}
          >
            {trackOptions.map((track) => (
              <option key={track}>{track}</option>
            ))}
          </select>
        </label>
      </div>
      {!isHost && (
        <p className={styles.hint}>当前设备只读：可复制为新方案，不能删除旧版本（仅主机）。</p>
      )}
      {query.isLoading && <p className={styles.hint}>正在读取策略库…</p>}
      {mutationError && (
        <p className={styles.error} role="alert">
          {mutationError}
        </p>
      )}
      {notice && (
        <p className="status-pill status-ok" role="status">
          {notice}
        </p>
      )}
      {diagnostics.length > 0 && (
        <p className={styles.hint}>
          策略存储诊断：{diagnostics.join("；")}
        </p>
      )}
      {!query.isLoading && versions.length === 0 && (
        <p className={styles.hint}>
          该赛道还没有保存的策略版本。请到“备战 → 比赛策略与主/备选”生成并保存。
        </p>
      )}
      {versions.length > 0 && (
        <div className={styles.tableWrap}>
          <table>
            <caption>策略版本历史（旧版本不可修改）</caption>
            <thead>
              <tr>
                <th>方案 / 版本</th>
                <th>状态</th>
                <th>赛制 / 赛程</th>
                <th>主方案</th>
                <th>备选方案</th>
                <th>倍率来源</th>
                <th>创建时间</th>
                <th>操作</th>
              </tr>
            </thead>
            <tbody>
              {ordered.map((version) => {
                const latest = latestByChain.get(version.strategyId) === version.versionNumber;
                const isConfirming = confirmingId === version.id;
                return (
                  <tr
                    key={version.id}
                    aria-label={`策略版本 v${version.versionNumber} · ${version.id}`}
                  >
                    <th scope="row">
                      {shortId(version.strategyId)} · v{version.versionNumber}
                    </th>
                    <td>{latest ? "当前版本 · 受保护" : "旧版本"}</td>
                    <td>{raceLabel(version)}</td>
                    <td>
                      {version.primary.stopCount} 停 · {version.primary.startingTyre} ·{" "}
                      {version.primary.expectedTimeSeconds.toFixed(1)} 秒
                    </td>
                    <td>
                      {version.backup.stopCount} 停 · {version.backup.startingTyre}
                    </td>
                    <td>{version.degradationSource}</td>
                    <td>{new Date(version.createdAt).toLocaleString("zh-CN")}</td>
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
                          <div
                            role="group"
                            aria-label={`确认删除策略版本 v${version.versionNumber}`}
                          >
                            <p>
                              确认删除旧版本 v{version.versionNumber}？删除后不可恢复；当前版本 v
                              {latestByChain.get(version.strategyId)} 仍保留。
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
