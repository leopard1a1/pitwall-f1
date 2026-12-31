import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import type {
  GameTelemetrySupportDto,
  GameTitle,
  TelemetryStatusDto,
  TrackBaselineDto,
  TrackDto,
} from "../api/contracts";
import { useSetupCatalog } from "../api/queries";
import { usePreparationStore } from "../state/preparationStore";
import { useBaselineTransferStore, useTrackContext } from "../state/trackContext";
import { gameLabel } from "../telemetry/presentation";
import { TrackSelector } from "../ui/TrackSelector";
import { telemetryPill } from "../ui/TelemetryStatusPill";

function conditionText(value: { trackName: string; isWet: boolean } | null): string {
  if (value === null) return "尚未加载";
  if (!value.trackName.trim()) return "未设置";
  return `${value.trackName} · ${value.isWet ? "湿地" : "干地"}`;
}

function factValue(track: TrackDto, key: string): string {
  const fact = track.facts.find((item) => item.key === key);
  if (!fact || !fact.isProvided || fact.value === null) return "未提供";
  return fact.unit ? `${fact.value} ${fact.unit}` : fact.value;
}

function demandValue(item: TrackDto["characteristics"][number]): string {
  if (item.unit === "0–100") return `${Math.round(item.value)} / 100`;
  return `${item.value} ${item.unit}`.trim();
}

export function TracksPage({
  game,
  telemetry,
  telemetrySupport,
}: {
  game: GameTitle;
  telemetry: TelemetryStatusDto;
  telemetrySupport?: GameTelemetrySupportDto;
}) {
  const setup = usePreparationStore((state) => state.setup);
  const strategy = usePreparationStore((state) => state.strategy);
  const navigate = useNavigate();
  const setupCatalogQuery = useSetupCatalog(game);
  const setPendingBaseline = useBaselineTransferStore((state) => state.setPending);
  const [baselinePreview, setBaselinePreview] = useState<{
    weather: "Dry" | "Wet";
    baseline: TrackBaselineDto;
  } | null>(null);
  const trackContext = useTrackContext(game);
  const track = trackContext.track;
  const support = telemetrySupport?.game === game ? telemetrySupport : undefined;
  const session = telemetry.session;
  const sessionTrack = session?.trackName?.trim() ?? "";
  const telemetryTrack = sessionTrack || "待识别";
  const pill = telemetryPill(telemetry, telemetrySupport);
  const gameTitle = support?.displayName ?? gameLabel(game);
  const isF123 = game === "F1_23";
  const catalog = trackContext.catalog;
  const selectedTrackName = trackContext.trackName;

  return (
    <div className="page">
      <div className="page-head">
        <div>
          <span className="eyebrow">CIRCUIT INTELLIGENCE · TRACK DIRECTORY</span>
          <div className="page-title">
            <h1>赛道情报</h1>
            <span className="chip">{support?.optionLabel ?? gameTitle}</span>
            {isF123 && <span className="chip warn">F1 23 · 26 条</span>}
          </div>
          <div className="page-sub">
            {isF123
              ? "F1 23 的 26 条主赛道：23 条赛历赛道与 3 条附加赛道；赛道选择与调校、计划、手动记录和顶栏共用。"
              : `${gameTitle} 保留 1.0.1 既有赛道名称清单；不继承 F1 23 的 26 条目录。`}
          </div>
        </div>
        <div className="page-actions">
          <Link
            to="/setup"
            className="btn btn-primary"
            aria-disabled={selectedTrackName === null}
            onClick={(event) => {
              if (selectedTrackName === null) event.preventDefault();
            }}
          >
            去调教台
          </Link>
          <Link to="/plan?view=strategy" className="btn">
            修改计划条件
          </Link>
        </div>
      </div>

      {trackContext.error && (
        <p className="notice bad" role="alert">
          无法读取当前游戏的赛道目录。请刷新页面重试；不会用其它游戏的赛道替代。
        </p>
      )}

      <section className="card">
        <div className="card-head">
          <div>
            <span className="eyebrow">TRACK SELECTION · SHARED CONTEXT</span>
            <h2 style={{ marginTop: 4 }}>当前游戏与赛道</h2>
            <div className="sub">
              {gameTitle} · 目录版本 {catalog?.version ?? "读取中"} · 选择会同步到顶栏、调教、计划、倍率与手动记录。
            </div>
          </div>
          <span className="badge info">{isF123 ? `${trackContext.tracks.length} 条可选` : "既有清单"}</span>
        </div>
        <div className="card-body">
          <TrackSelector
            id="tracks-page-track"
            game={game}
            trackName={trackContext.trackName}
            tracks={trackContext.tracks}
            onChange={(name) => trackContext.setTrackName(name)}
          />
          {trackContext.loading && <p role="status">正在读取赛道目录…</p>}
          {catalog && <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6 }}>{catalog.verificationNote}</p>}
        </div>
      </section>

      {isF123 && track && (
        <>
          <section className="track-hero" aria-label="已选赛道事实">
            <div className="track-title-card">
              <span className="round">
                已选赛道 · {track.trackType}
              </span>
              <h2 style={{ margin: "3px 0", fontSize: 30, letterSpacing: "-0.02em" }}>{track.name}</h2>
              <div className="circuit">
                {track.originalName} · {track.grandPrix} · {track.country} / {track.city}
              </div>
              <div className="row" style={{ marginTop: 14 }}>
                {track.isAdditional && <span className="badge warn">附加</span>}
                <span className="chip">长度 {factValue(track, "length")}</span>
                <span className="chip">弯道 {factValue(track, "turns")}</span>
                <span className="chip">标准圈数 {factValue(track, "standard_laps")}</span>
                <span className="chip">来源：公开资料 · 未做游戏内逐项核对</span>
              </div>
              <p className="muted" style={{ fontSize: 11.5, marginTop: 14, maxWidth: 680, lineHeight: 1.6 }}>
                事实与模型值分开显示：长度、弯道数与标准圈数来自公开赛历/赛道资料；赛道特性为 PitWall 模型估算，
                不代表游戏官方数据。共用赛道选择只影响本地建议和记录，不改变遥测协议对原始赛道 ID 的识别。
              </p>
            </div>
            <div className="stat">
              <span className="label">可搜索别名</span>
              <span className="value" style={{ fontSize: 14, lineHeight: 1.5 }}>{track.aliases.slice(0, 5).join(" / ")}</span>
              <span className="hint">中文名、英文名、分站名和别名均可检索</span>
            </div>
            <div className="stat">
              <span className="label">遥测原始识别</span>
              <span className="value mono" style={{ fontSize: 18 }}>{telemetryTrack}</span>
              <span className="hint">{session ? "来自当前有效场次，只作协议识别" : "尚无有效场次"}</span>
            </div>
          </section>

          <section className="grid-2">
            <div className="card">
              <div className="card-head">
                <div>
                  <span className="eyebrow">TRACK DEMANDS</span>
                  <h2 style={{ marginTop: 4 }}>赛道需求与特性</h2>
                  <div className="sub">供后续赛道上下文使用；全部为 PitWall 模型值，不是游戏事实</div>
                </div>
                <span className="badge warn">模型值 · 非官方</span>
              </div>
              <div className="card-body">
                {track.characteristicsComplete ? (
                  <div className="track-demand-list">
                    {track.characteristics.map((item) => {
                      const percent = item.unit === "0–100"
                        ? Math.max(0, Math.min(100, item.value))
                        : Math.min(100, item.value * 4);
                      return (
                        <div className="track-demand-row" key={item.key}>
                          <span className="k">{item.label}</span>
                          <span className="track-demand-bar" aria-hidden="true">
                            <span style={{ width: `${percent}%` }} />
                          </span>
                          <span className="v mono">{demandValue(item)}</span>
                        </div>
                      );
                    })}
                    <p className="dim" style={{ fontSize: 10.5, marginTop: 10, lineHeight: 1.6 }}>
                      特性来源：{track.characteristics[0]?.source}。{track.characteristics[0]?.note}
                    </p>
                  </div>
                ) : (
                  <div className="empty" style={{ padding: "26px 18px" }}>
                    <strong>该赛道特性不完整</strong>
                    <p>缺失项不会用名称、长度或默认值补齐。</p>
                  </div>
                )}
              </div>
            </div>

            <div className="card">
              <div className="card-head">
                <div>
                  <span className="eyebrow">FACTS &amp; SOURCES</span>
                  <h2 style={{ marginTop: 4 }}>赛道事实与来源</h2>
                  <div className="sub">有来源才显示为事实；缺失显示“未提供”</div>
                </div>
                <span className="badge neutral">公开资料</span>
              </div>
              <div className="card-body">
                <div className="data-list">
                  {track.facts.map((fact) => (
                    <div className="data-row" key={fact.key}>
                      <span className="k">{fact.label}</span>
                      <span className="v">
                        {fact.isProvided && fact.value !== null
                          ? `${fact.value}${fact.unit ? ` ${fact.unit}` : ""}`
                          : "未提供"}
                        <br />
                        <small>{fact.source}</small>
                      </span>
                    </div>
                  ))}
                </div>
              </div>
            </div>
          </section>

          <section className="card">
            <div className="card-head">
              <div>
                <span className="eyebrow">BASELINES</span>
                <h2 style={{ marginTop: 4 }}>干地与湿地基准</h2>
                <div className="sub">
                  当前可用：干地 {catalog?.dryBaselineCount ?? 0} 条 · 湿地 {catalog?.wetBaselineCount ?? 0} 条
                </div>
              </div>
              <span className="badge warn">只有经核对才启用</span>
            </div>
            <div className="card-body">
              <div className="grid-2">
                <div className="baseline-card">
                  <strong>干地基准</strong>
                  <p>{track.dryBaselineNote}</p>
                  <button
                    type="button"
                    className="btn"
                    disabled={track.dryBaseline === null}
                    onClick={() => {
                      if (track.dryBaseline) setBaselinePreview({ weather: "Dry", baseline: track.dryBaseline });
                    }}
                  >
                    载入干地基准
                  </button>
                  {track.dryBaseline === null && (
                    <p className="dim" role="note">按钮已禁用：{track.dryBaselineNote}。不会用未核对旧基线或模型值冒充。</p>
                  )}
                </div>
                <div className="baseline-card">
                  <strong>湿地基准</strong>
                  <p>{track.wetBaselineNote}</p>
                  <button
                    type="button"
                    className="btn"
                    disabled={track.wetBaseline === null}
                    onClick={() => {
                      if (track.wetBaseline) setBaselinePreview({ weather: "Wet", baseline: track.wetBaseline });
                    }}
                  >
                    载入湿地基准
                  </button>
                  {track.wetBaseline === null && (
                    <p className="dim" role="note">按钮已禁用：{track.wetBaselineNote}。不会用未核对旧基线或模型值冒充。</p>
                  )}
                </div>
              </div>
              {baselinePreview && (
                <div className="baseline-preview" role="group" aria-label="确认带入基准字段">
                  <strong>
                    {baselinePreview.weather === "Dry" ? "干地" : "湿地"}基准：{baselinePreview.baseline.name}
                  </strong>
                  <p className="dim">
                    来源：{baselinePreview.baseline.source} · {baselinePreview.baseline.verificationNote}
                  </p>
                  <p className="dim">
                    将带入以下字段到调教当前值（不会自动保存版本；已锁定的字段保持原值）：
                  </p>
                  <ul className="baseline-fields">
                    {(setupCatalogQuery.data?.parameters ?? []).map((definition) => {
                      const value = baselinePreview.baseline.values[definition.parameter];
                      return (
                        <li key={definition.parameter}>
                          {definition.name}：
                          {value === undefined
                            ? "未提供"
                            : `${value}${definition.unit ? ` ${definition.unit}` : ""}`}
                        </li>
                      );
                    })}
                  </ul>
                  <div className="row">
                    <button
                      type="button"
                      className="btn btn-primary"
                      onClick={() => {
                        setPendingBaseline({
                          game,
                          trackName: track.name,
                          weather: baselinePreview.weather,
                          name: baselinePreview.baseline.name,
                          source: baselinePreview.baseline.source,
                          verificationNote: baselinePreview.baseline.verificationNote,
                          values: baselinePreview.baseline.values,
                        });
                        setBaselinePreview(null);
                        navigate("/setup");
                      }}
                    >
                      确认带入调教当前值
                    </button>
                    <button type="button" className="btn" onClick={() => setBaselinePreview(null)}>
                      取消
                    </button>
                  </div>
                </div>
              )}
              <p className="dim" style={{ fontSize: 10.5, lineHeight: 1.6, marginTop: 12 }}>
                基准必须同时匹配当前游戏、赛道与目录版本，并通过统一 21 项调校目录的完整校验；载入只带入当前调校草案，
                不自动保存，也不覆盖已有方案版本。地图上的“23 条干/湿基准”不是本项目数据，计数只按实际可用数显示。
              </p>
            </div>
          </section>

          <section className="card">
            <div className="card-head">
              <div>
                <span className="eyebrow">F1 23 CIRCUIT LIST</span>
                <h2 style={{ marginTop: 4 }}>26 条主赛道</h2>
                <div className="sub">前 23 条为赛历赛道，后 3 条带有“附加”标记</div>
              </div>
              <span className="badge info">26 条</span>
            </div>
            <div className="card-body flush">
              <div className="table-wrap">
                <table className="table">
                  <caption className="sr-only">F1 23 的 26 条主赛道</caption>
                  <thead>
                    <tr>
                      <th scope="col">序号</th>
                      <th scope="col">赛道中文名</th>
                      <th scope="col">赛道原名</th>
                      <th scope="col">分站</th>
                      <th scope="col">类型</th>
                      <th scope="col">长度 / 弯道 / 圈数</th>
                      <th scope="col">选择</th>
                    </tr>
                  </thead>
                  <tbody>
                    {trackContext.tracks.map((item) => (
                      <tr key={item.id} aria-current={item.name === selectedTrackName ? "true" : undefined}>
                        <td>{item.order}</td>
                        <th scope="row">{item.name}</th>
                        <td>{item.originalName}</td>
                        <td>{item.grandPrix}</td>
                        <td>{item.isAdditional ? <span className="badge warn">附加</span> : "赛历"}</td>
                        <td>{factValue(item, "length")} / {factValue(item, "turns")} / {factValue(item, "standard_laps")}</td>
                        <td>
                          <button
                            type="button"
                            className="btn btn-sm"
                            onClick={() => trackContext.setTrackName(item.name)}
                          >
                            {item.name === selectedTrackName ? "当前选择" : "选择"}
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          </section>

          <section className="grid-2">
            <div className="card">
              <div className="card-head">
                <div>
                  <span className="eyebrow">CURRENT CONTEXT</span>
                  <h2 style={{ marginTop: 4 }}>工作台与遥测上下文</h2>
                  <div className="sub">调校与计划正在使用的真实赛道条件</div>
                </div>
                <span className="badge neutral">共享选择</span>
              </div>
              <div className="card-body">
                <div className="data-list">
                  <div className="data-row"><span className="k">调教上下文</span><span className="v">{conditionText(setup)}</span></div>
                  <div className="data-row"><span className="k">计划上下文</span><span className="v">{conditionText(strategy)}</span></div>
                  <div className="data-row"><span className="k">遥测原始识别赛道</span><span className="v">{telemetryTrack}</span></div>
                  <div className="data-row"><span className="k">当前遥测状态</span><span className="v">{pill.text}</span></div>
                  <div className="data-row"><span className="k">赛道特性覆盖</span><span className="v">{track.characteristicsComplete ? "12 / 12 模型字段完整" : "不完整"}</span></div>
                  <div className="data-row"><span className="k">可用干湿基准</span><span className="v">{catalog?.dryBaselineCount ?? 0} / {catalog?.wetBaselineCount ?? 0}</span></div>
                </div>
                <p className="dim" style={{ fontSize: 10.5, marginTop: 12, lineHeight: 1.6 }}>
                  本页当前游戏和赛道与顶栏、调校、计划、手动记录共用同一份选择；切换游戏时旧游戏选择不会沿用。
                </p>
              </div>
            </div>

            <div className="card">
              <div className="card-head">
                <div>
                  <span className="eyebrow">SOURCE &amp; BOUNDARY</span>
                  <h2 style={{ marginTop: 4 }}>数据边界</h2>
                  <div className="sub">不补造评分、天气预测或游戏官方数据</div>
                </div>
                <span className="badge neutral">G3</span>
              </div>
              <div className="card-body">
                <ul className="missing">
                  <li>F1 23 目录只包含这 26 条主赛道，不提供短布局、反向布局或其它游戏赛道。</li>
                  <li>赛道需求条、轮胎压力与制动等数值是模型值，页面已逐项标识，不作为游戏事实。</li>
                  <li>可搜索字段包括中文名、英文名、分站名与别名；缺少核对来源的事实显示“未提供”。</li>
                  <li>F1 24／F1 25 仍保留各自既有赛道清单、数量与支持状态，不继承 F1 23 目录。</li>
                  <li>本阶段不触发自动推荐；基准与特性会供后续 G5 使用。</li>
                </ul>
              </div>
            </div>
          </section>
        </>
      )}

      {!isF123 && (
        <section className="card">
          <div className="card-head">
            <div>
              <span className="eyebrow">LEGACY TRACK LIST</span>
              <h2 style={{ marginTop: 4 }}>既有赛道名称清单</h2>
              <div className="sub">与 1.0.1 一致；仅名称，未核对长度、弯道、圈数、特性或基准</div>
            </div>
            <span className="badge warn">{gameTitle} · {trackContext.tracks.length} 项</span>
          </div>
          <div className="card-body flush">
            <div className="table-wrap">
              <table className="table">
                <caption className="sr-only">{gameTitle} 既有赛道名称清单</caption>
                <thead>
                  <tr><th scope="col">序号</th><th scope="col">赛道名称</th><th scope="col">来源状态</th></tr>
                </thead>
                <tbody>
                  {trackContext.tracks.map((item) => (
                    <tr key={item.id}>
                      <td>{item.order}</td>
                      <th scope="row">{item.name}</th>
                      <td>仅名称 · 来源未核对</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </section>
      )}

      {isF123 && !track && (
        <section className="card">
          <div className="card-body">
            <div className="empty" style={{ padding: "32px 18px" }}>
              <strong>请选择一条 F1 23 赛道</strong>
              <p>切换游戏后旧选择不会沿用；请从目录中选择，或使用上方搜索按中文、英文、分站、别名查找。</p>
            </div>
          </div>
        </section>
      )}

      {support && (
        <p className="notice">
          <strong>{support.optionLabel}：</strong>
          {support.hint}
        </p>
      )}
    </div>
  );
}
