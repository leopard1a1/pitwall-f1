import { useState } from "react";
import { ApiRequestError } from "../api/client";
import type { ReminderDto } from "../api/contracts";
import { useAckReminder, useReminders } from "../api/queries";
import styles from "./RemindersPanel.module.css";

function severityLabel(severity: ReminderDto["severity"]): string {
  return severity === "Critical" ? "紧急" : severity === "Warning" ? "警告" : "提示";
}

function severityClass(severity: ReminderDto["severity"]): string {
  return severity === "Critical"
    ? "status-pill status-error"
    : severity === "Warning"
      ? "status-pill status-warning"
      : "status-pill status-neutral";
}

function dateTime(value: string): string {
  return new Date(value).toLocaleString("zh-CN", {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hour12: false,
  });
}

export function RemindersPanel({ csrfToken }: { csrfToken: string }) {
  const remindersQuery = useReminders();
  const ack = useAckReminder(csrfToken);
  const [actionError, setActionError] = useState<string | null>(null);
  const all = remindersQuery.data?.reminders ?? [];
  const active = all.filter((item) => item.active);
  const inactive = all.filter((item) => !item.active).slice(0, 8);
  const requestError = remindersQuery.error ?? ack.error;
  const errorMessage =
    actionError ??
    (requestError instanceof ApiRequestError
      ? `${requestError.message} ${requestError.nextAction}`
      : requestError
        ? "离线提醒请求未完成，请重试。"
        : null);

  const acknowledge = (reminder: ReminderDto) => {
    setActionError(null);
    ack.mutate(reminder.id, {
      onError: (error) =>
        setActionError(
          error instanceof ApiRequestError ? `${error.message} ${error.nextAction}` : "确认未完成，请重试。",
        ),
    });
  };

  return (
    <section className={`surface ${styles.panel}`} aria-label="离线提醒">
      <div className={styles.header}>
        <div>
          <p className="eyebrow">OFFLINE RULES · {remindersQuery.data?.ruleVersion ?? "reminders-v1"}</p>
          <h2>离线提醒（{active.length}）</h2>
          <p>
            由本机离线规则从有效游戏读数产生；缺数据不生成提醒。提醒只建议人工确认，不修改策略、不操作游戏，AI 或语音不可用时照常工作。
          </p>
        </div>
        <span className={`status-pill ${active.length > 0 ? "status-warning" : "status-neutral"}`}>
          {active.length > 0 ? "有活跃提醒" : "没有活跃提醒"}
        </span>
      </div>

      {remindersQuery.isLoading && <p role="status">正在读取离线提醒…</p>}
      {errorMessage && <p className={styles.error} role="alert">{errorMessage}</p>}
      {!remindersQuery.isLoading && active.length === 0 && (
        <p className={styles.empty}>
          当前没有活跃提醒。提醒只在收到有效游戏数据、规则成立且冷却结束后出现，不会编造缺失数据。
        </p>
      )}
      {active.length > 0 && (
        <ul className={styles.list}>
          {active.map((reminder) => (
            <li key={reminder.id} className={styles.item}>
              <div className={styles.itemHeader}>
                <span className={severityClass(reminder.severity)}>{severityLabel(reminder.severity)}</span>
                <strong>{reminder.title}</strong>
                <small>{dateTime(reminder.occurredAt)}</small>
              </div>
              <p>{reminder.detail}</p>
              <small>依据：{reminder.basis}</small>
              <p className={styles.action}>建议：{reminder.suggestedAction}</p>
              <div className={styles.itemFooter}>
                {reminder.acknowledged ? (
                  <span className="status-pill status-neutral">已确认</span>
                ) : (
                  <button
                    type="button"
                    className="button button-secondary"
                    disabled={ack.isPending}
                    onClick={() => acknowledge(reminder)}
                  >
                    {ack.isPending ? "正在确认…" : "确认提醒"}
                  </button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
      {inactive.length > 0 && (
        <details className={styles.history}>
          <summary>最近结束的提醒（{inactive.length}）</summary>
          <ul>
            {inactive.map((reminder) => (
              <li key={reminder.id}>
                <span>{dateTime(reminder.occurredAt)}</span>
                <strong>{reminder.title}</strong>
                <small>
                  条件已解除{reminder.acknowledged ? " · 曾确认" : ""}{reminder.severity === "Critical" ? " · 严重" : ""}
                </small>
              </li>
            ))}
          </ul>
        </details>
      )}
    </section>
  );
}
