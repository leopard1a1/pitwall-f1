import { useEffect, useState } from "react";
import { ApiRequestError } from "../api/client";
import type { DriverPreferenceDto, DriverProfileDto, ProfileDimensionDto } from "../api/contracts";
import {
  useClearProfile,
  usePreferences,
  useProfile,
  useSavePreferences,
} from "../api/queries";
import { PageHeader } from "./PageHeader";
import styles from "./ProfilePage.module.css";

type WetFilter = "all" | "dry" | "wet";

const filters: Array<[WetFilter, string]> = [
  ["all", "全部天气"],
  ["dry", "干地"],
  ["wet", "湿地"],
];

function errorText(error: unknown): string | null {
  if (error instanceof ApiRequestError) return `${error.message} ${error.nextAction}`;
  return error ? "操作未完成，请重试。" : null;
}

function decisionText(dimension: ProfileDimensionDto): string {
  if (dimension.status !== "Available" || dimension.value === null) return "—";
  if (dimension.dimension === "LapTimeConsistency") {
    return `${Math.round(dimension.value * 100)}%`;
  }
  if (dimension.dimension === "SpeedVariation") {
    return `${dimension.value.toFixed(2)} 秒`;
  }
  return String(dimension.value);
}

function dateText(value: string | null): string {
  return value ? new Date(value).toLocaleString("zh-CN") : "尚未清空";
}

function ProfileContent({ profile }: { profile: DriverProfileDto }) {
  return (
    <>
      <section className={`surface ${styles.summary}`} aria-labelledby="profile-summary-title">
        <div>
          <p className="eyebrow">DATA-DERIVED PROFILE</p>
          <h2 id="profile-summary-title">驾驶画像 · 总体{profile.overallBand}</h2>
          <p>
            有效圈 <strong>{profile.validLapCount}</strong> · 场次 <strong>{profile.sessionCount}</strong> · 整体置信{" "}
            {Math.round(profile.overallConfidence * 100)}% · 清理纪元 {dateText(profile.clearedAt)}
          </p>
        </div>
        <span className="status-pill status-warning">仅真实游戏数据</span>
      </section>

      {profile.diagnostics.length > 0 && (
        <p className={styles.warning} role="status">
          部分场次或文件无法读取，以下结论只使用可用资料：{profile.diagnostics[0]}
        </p>
      )}

      <div className={styles.dimensions}>
        {profile.dimensions.map((dimension) => (
          <article key={dimension.dimension} className={`surface ${styles.dimension}`} aria-label={dimension.name}>
            <header className={styles.dimensionHeader}>
              <h3>{dimension.name}</h3>
              <span
                className={`status-pill ${
                  dimension.status === "Available"
                    ? "status-ok"
                    : dimension.status === "InsufficientSamples"
                      ? "status-warning"
                      : "status-neutral"
                }`}
              >
                {dimension.status === "Available"
                  ? "已有结论"
                  : dimension.status === "InsufficientSamples"
                    ? "样本不足"
                    : "数据不支持"}
              </span>
            </header>
            <div className={styles.decision}>
              <strong>{decisionText(dimension)}</strong>
              <span>{dimension.status === "Available" ? dimension.band : dimension.band}</span>
            </div>
            <p className={styles.meta}>
              有效圈 {dimension.sampleLaps} · 场次 {dimension.sampleSessions} ·
              {dimension.status === "Available" ? ` 置信 ${Math.round(dimension.confidence * 100)}%` : " 不输出结论"}
            </p>
            {dimension.basis.length > 0 && (
              <p className={styles.basis}>依据：{dimension.basis.join("、")}</p>
            )}
            {dimension.limitations.map((limitation) => (
              <p key={limitation} className={styles.limitation}>{limitation}</p>
            ))}
          </article>
        ))}
      </div>
    </>
  );
}

export function ProfilePage({ isHost, csrfToken }: { isHost: boolean; csrfToken: string }) {
  const [wetFilter, setWetFilter] = useState<WetFilter>("all");
  const [risk, setRisk] = useState<DriverPreferenceDto["riskAppetite"]>("Balanced");
  const [priority, setPriority] = useState<DriverPreferenceDto["priority"]>("Balanced");
  const [confirmingClear, setConfirmingClear] = useState(false);
  const profile = useProfile("F1_25", wetFilter);
  const preferences = usePreferences("F1_25");
  const savePreference = useSavePreferences(csrfToken, "F1_25");
  const clearProfile = useClearProfile(csrfToken, "F1_25");

  useEffect(() => {
    if (preferences.data) {
      setRisk(preferences.data.riskAppetite);
      setPriority(preferences.data.priority);
    }
  }, [preferences.data]);

  const errorMessage = errorText(profile.error ?? preferences.error ?? savePreference.error ?? clearProfile.error);
  const submitPreference = () => {
    if (!preferences.data) return;
    savePreference.mutate({
      game: "F1_25",
      revision: preferences.data.revision,
      riskAppetite: risk,
      priority,
    });
  };
  const submitClear = () => {
    clearProfile.mutate(undefined, { onSuccess: () => setConfirmingClear(false) });
  };

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="DRIVER DNA"
        title="我的驾驶"
        description="画像只从真实游戏的有效圈积累，按游戏与干湿条件筛选；个人偏好单独保存，清空画像不删除历史、车库或偏好。"
      />

      <div className={styles.filters} role="group" aria-label="干湿条件筛选">
        {filters.map(([value, label]) => (
          <button
            key={value}
            type="button"
            className={value === wetFilter ? "button button-primary" : "button button-secondary"}
            aria-pressed={value === wetFilter}
            onClick={() => setWetFilter(value)}
          >
            {label}
          </button>
        ))}
        <span className={styles.filterHint}>当前为 F1 25；切换游戏将在多游戏目录阶段接入。</span>
      </div>

      {errorMessage && <p className={styles.error} role="alert">{errorMessage}</p>}
      {profile.isLoading && <p role="status">正在从已归档的真实圈数据计算画像…</p>}
      {profile.isError && (
        <button type="button" className="button button-secondary" onClick={() => void profile.refetch()}>
          重试读取画像
        </button>
      )}
      {profile.data && <ProfileContent profile={profile.data} />}

      <div className={styles.bottomGrid}>
        <section className={`surface ${styles.preferenceCard}`} aria-labelledby="preference-title">
          <div>
            <p className="eyebrow">PREFERENCES</p>
            <h2 id="preference-title">比赛偏好（独立于画像）</h2>
            <p>偏好不会改变已从数据得出的画像，只影响后续调教与策略的取舍。局域网设备也可修改。</p>
          </div>
          <div className={styles.preferenceFields}>
            <label htmlFor="risk-preference">
              驾驶取向
              <select id="risk-preference" value={risk} onChange={(event) => setRisk(event.target.value as typeof risk)}>
                <option value="Conservative">保守</option>
                <option value="Balanced">均衡</option>
                <option value="Aggressive">激进</option>
              </select>
            </label>
            <label htmlFor="priority-preference">
              首要目标
              <select id="priority-preference" value={priority} onChange={(event) => setPriority(event.target.value as typeof priority)}>
                <option value="Balanced">均衡</option>
                <option value="Tyres">优先保胎</option>
                <option value="Fuel">优先省油</option>
              </select>
            </label>
          </div>
          {savePreference.isSuccess && (
            <p className="status-pill status-ok" role="status">偏好已保存 · 修订 {savePreference.data.revision}</p>
          )}
          <div className={styles.actions}>
            <button
              type="button"
              className="button button-primary"
              onClick={submitPreference}
              disabled={!preferences.data || savePreference.isPending}
            >
              {savePreference.isPending ? "正在保存…" : "保存偏好"}
            </button>
            <span className={styles.revision}>偏好修订 {preferences.data?.revision ?? "—"}</span>
          </div>
        </section>

        <section className={`surface ${styles.dangerCard}`} aria-labelledby="clear-profile-title">
          <div>
            <p className="eyebrow">HOST ONLY</p>
            <h2 id="clear-profile-title">清空驾驶画像</h2>
            <p>清空只清除计算出的画像并写入清理纪元；历史比赛、车库、对话与个人偏好全部保留，之后只用新数据重新积累。</p>
          </div>
          {isHost ? (
            <>
              <button
                type="button"
                className="button button-secondary"
                onClick={() => setConfirmingClear(true)}
                disabled={clearProfile.isPending}
              >
                清空驾驶画像
              </button>
              {confirmingClear && (
                <div className={styles.confirm} role="alertdialog" aria-label="确认清空驾驶画像">
                  <p>确认清空当前计算画像？此操作不会删除历史比赛或个人偏好，也不会自动备份。</p>
                  <div className={styles.actions}>
                    <button type="button" className="button button-primary" onClick={submitClear} disabled={clearProfile.isPending}>
                      {clearProfile.isPending ? "正在清空…" : "确认清空画像"}
                    </button>
                    <button
                      type="button"
                      className="button button-secondary"
                      onClick={() => setConfirmingClear(false)}
                      disabled={clearProfile.isPending}
                    >
                      取消
                    </button>
                  </div>
                </div>
              )}
              {clearProfile.isSuccess && (
                <p className="status-pill status-ok" role="status">画像已清空，历史与偏好保留</p>
              )}
            </>
          ) : (
            <p className={styles.remote}>清空画像只允许在主机确认后执行。</p>
          )}
        </section>
      </div>
    </div>
  );
}
