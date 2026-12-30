import { useState } from "react";
import type { AiConversationRecordDto, StrategyProposalDto } from "../api/contracts";
import { useAiConversation, useAiConversations, useAiProposals } from "../api/queries";
import { PageHeader } from "./PageHeader";
import styles from "./RecordsPage.module.css";

function dateTime(value: string): string {
  return new Date(value).toLocaleString("zh-CN", {
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
  });
}

function signed(value: number): string {
  const sign = value > 0 ? "+" : value < 0 ? "−" : "";
  return `${sign}${Math.abs(value).toFixed(2)} 秒`;
}

function proposalStatusLabel(status: StrategyProposalDto["status"]): string {
  switch (status) {
    case "Pending":
      return "待采用";
    case "Adopted":
      return "已采用";
    case "Ignored":
      return "已忽略";
    case "Expired":
      return "已过期";
    case "Rejected":
      return "已拒绝";
  }
}

function proposalStatusClass(status: StrategyProposalDto["status"]): string {
  switch (status) {
    case "Adopted":
      return "status-pill status-ok";
    case "Pending":
      return "status-pill status-warning";
    case "Ignored":
      return "status-pill status-neutral";
    case "Rejected":
    case "Expired":
      return "status-pill status-error";
  }
}

function decisionLabel(decision: string): string {
  switch (decision) {
    case "Adopted":
      return "已采用";
    case "Ignored":
      return "已忽略";
    case "Expired":
      return "已过期";
    case "Rejected":
      return "已拒绝";
    default:
      return decision;
  }
}

function adjustmentLabels(proposal: StrategyProposalDto): string[] {
  const adjustments = proposal.adjustments;
  const labels: string[] = [];
  if (adjustments.risk) labels.push(`风险：${adjustments.risk}`);
  if (adjustments.preferencePriority) labels.push(`首要目标：${adjustments.preferencePriority}`);
  if (adjustments.lapDeltaSeconds !== null) labels.push(`基准圈速 ${signed(adjustments.lapDeltaSeconds)} / 圈`);
  if (adjustments.pitLaneDeltaSeconds !== null) labels.push(`进站损失 ${signed(adjustments.pitLaneDeltaSeconds)} / 次`);
  if (adjustments.fuelPerLapKg !== null) labels.push(`每圈油耗 ${adjustments.fuelPerLapKg.toFixed(2)} kg`);
  if (adjustments.degradationSecondsPerLap !== null) {
    labels.push(`手动损耗倍率 ${adjustments.degradationSecondsPerLap.toFixed(3)} 秒/圈`);
  }

  return labels;
}

function ConversationDetail({ record }: { record: AiConversationRecordDto }) {
  return (
    <section className={`surface ${styles.detail}`} aria-label="对话详情">
      <header className={styles.detailHeader}>
        <div>
          <p className="eyebrow">CONVERSATION RECORD</p>
          <h2>{record.title}</h2>
          <p>
            会话 {record.id} · 开始 {dateTime(record.startedAt)} · 更新 {dateTime(record.updatedAt)} ·{" "}
            {record.turns.length} 轮 · {record.decisions.length} 条决策
          </p>
        </div>
        <span className="status-pill status-neutral">主机本地记录</span>
      </header>
      <p className={styles.note}>
        记录只保存文字问题、回答、证据、模型标记、试算与采用/忽略决策；不保存原始录音，也不包含 AI 密钥。
      </p>

      <section aria-labelledby="turn-list-title">
        <h3 id="turn-list-title">对话轮次</h3>
        {record.turns.length === 0 ? (
          <p className={styles.hint}>该会话没有对话轮次。</p>
        ) : (
          <ol className={styles.turns}>
            {record.turns.map((turn) => (
              <li key={turn.sequence} className={styles.turn}>
                <header>
                  <span>#{turn.sequence} · {dateTime(turn.at)} · 页面 {turn.page}</span>
                  <span className={`status-pill ${turn.usedFallback ? "status-warning" : "status-info"}`}>
                    {turn.usedFallback ? "内置规则摘要（非 AI）" : "AI 生成，仅供参考"}
                  </span>
                </header>
                <p className={styles.question}><strong>你：</strong>{turn.question}</p>
                <p className={styles.answer}><strong>工程师：</strong>{turn.answer}</p>
                <div className={styles.meta}>
                  <small>依据：{turn.evidenceIds.length > 0 ? turn.evidenceIds.join("、") : "无"}</small>
                  <small>模型：{turn.model ?? "无（回退/内置）"} · 状态 {turn.state}</small>
                  {turn.error && <small>错误：{turn.error}</small>}
                  {turn.proposalId && (
                    <small>
                      提案：{turn.proposalId.slice(0, 8)}… ·{" "}
                      {turn.proposalStatus ? proposalStatusLabel(turn.proposalStatus) : "状态未知"}
                    </small>
                  )}
                </div>
                {turn.trial && (
                  <div className={styles.trial}>
                    <strong>试算（当前方案未变）</strong>
                    <p>{turn.trial.appliedChanges.join("；")}</p>
                    <small>
                      主方案 {turn.trial.basePrimary.expectedTimeSeconds.toFixed(2)} →{" "}
                      {turn.trial.trialPrimary.expectedTimeSeconds.toFixed(2)} 秒（{signed(turn.trial.primaryDeltaSeconds)}）· 基准 v
                      {turn.trial.baseVersionNumber}
                    </small>
                    <small>{turn.trial.notice} {turn.trial.disclaimer}</small>
                  </div>
                )}
              </li>
            ))}
          </ol>
        )}
      </section>

      <section aria-labelledby="decision-list-title">
        <h3 id="decision-list-title">采用 / 忽略 / 过期决策</h3>
        {record.decisions.length === 0 ? (
          <p className={styles.hint}>该会话尚未记录采用或忽略决策。</p>
        ) : (
          <ol className={styles.decisions}>
            {record.decisions.map((decision) => (
              <li key={decision.sequence}>
                <span className="status-pill status-neutral">{decisionLabel(decision.decision)}</span>
                <span>#{decision.sequence} · {dateTime(decision.at)} · 提案 {decision.proposalId.slice(0, 8)}…</span>
                {decision.adoptedVersionNumber !== null && (
                  <strong>已采用为策略版本 {decision.adoptedVersionNumber}</strong>
                )}
                {decision.reason && <small>{decision.reason}</small>}
              </li>
            ))}
          </ol>
        )}
      </section>
    </section>
  );
}

function ProposalSummary({ proposal }: { proposal: StrategyProposalDto }) {
  const labels = adjustmentLabels(proposal);
  return (
    <article className={styles.proposal} aria-label={`提案 ${proposal.id.slice(0, 8)}`}>
      <header>
        <strong className={proposalStatusClass(proposal.status)}>{proposalStatusLabel(proposal.status)}</strong>
        <small>{dateTime(proposal.createdAt)} · 基准 v{proposal.baseVersionNumber} · {proposal.trackName}</small>
      </header>
      <p>{proposal.answer}</p>
      {labels.length > 0 && (
        <ul>
          {labels.map((label) => <li key={label}>{label}</li>)}
        </ul>
      )}
      {proposal.trial && (
        <small>
          试算主方案变化 {signed(proposal.trial.primaryDeltaSeconds)} · {proposal.trial.notice}
        </small>
      )}
      {proposal.adoptedVersionNumber !== null && (
        <strong>已采用为策略版本 {proposal.adoptedVersionNumber}</strong>
      )}
      {proposal.reason && <small>{proposal.reason}</small>}
      <small>依据：{proposal.evidenceIds.join("、")} · 模型 {proposal.model ?? "无"}</small>
    </article>
  );
}

export function RecordsPage({ isHost }: { isHost: boolean }) {
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const conversations = useAiConversations(isHost);
  const list = conversations.data?.conversations ?? [];
  const effectiveId = selectedId ?? list[0]?.id ?? null;
  const detailQuery = useAiConversation(effectiveId, isHost);
  const proposalsQuery = useAiProposals(isHost);

  if (!isHost) {
    return (
      <div className={styles.page}>
        <PageHeader
          eyebrow="AI RECORDS"
          title="对话与提案记录"
          description="本机保存的文字对话、证据、试算、AI 提案与采用/忽略决策。"
        />
        <section className="surface">
          <p>对话与提案记录仅主机可查看；当前设备只读，无法读取主机记录。</p>
        </section>
      </div>
    );
  }

  const listError = conversations.error ?? detailQuery.error ?? proposalsQuery.error;
  const diagnostics = conversations.data?.diagnostics ?? [];
  const proposalDiagnostics = proposalsQuery.data?.diagnostics ?? [];

  return (
    <div className={styles.page}>
      <PageHeader
        eyebrow="AI RECORDS"
        title="对话与提案记录"
        description="本机保存的文字对话、证据、试算、AI 提案与采用/忽略/过期决策；仅主机可查看和刷新。记录不包含 AI 密钥，也不保存原始录音。"
      />
      <div className={styles.toolbar}>
        <button
          type="button"
          className="button button-secondary"
          onClick={() => {
            void conversations.refetch();
            void detailQuery.refetch();
            void proposalsQuery.refetch();
          }}
        >
          刷新记录
        </button>
        <span className={styles.hint}>对话与提案按更新时间由服务端排序；记录损坏时保留原文件并显示诊断。</span>
      </div>
      {listError && (
        <p className={styles.error} role="alert">
          无法读取全部记录：{listError instanceof Error ? listError.message : "请稍后重试。"}
        </p>
      )}
      {(diagnostics.length > 0 || proposalDiagnostics.length > 0) && (
        <p className={styles.diagnostics} role="status">
          有 {diagnostics.length + proposalDiagnostics.length} 个记录损坏，已隔离并保留原文件；其余记录仍可读取。
        </p>
      )}

      <div className={styles.layout}>
        <section className={`surface ${styles.list}`} aria-label="对话记录列表">
          <h2>对话记录（{list.length}）</h2>
          {conversations.isLoading ? (
            <p role="status">正在读取对话记录…</p>
          ) : list.length === 0 ? (
            <p className={styles.hint}>还没有保存的对话记录。</p>
          ) : (
            <ul>
              {list.map((item) => (
                <li key={item.id}>
                  <button
                    type="button"
                    className={item.id === effectiveId ? styles.itemActive : styles.item}
                    onClick={() => setSelectedId(item.id)}
                    aria-current={item.id === effectiveId ? "true" : undefined}
                  >
                    <strong>{item.title}</strong>
                    <small>
                      {dateTime(item.updatedAt)} · {item.turnCount} 轮 · {item.decisionCount} 条决策
                    </small>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </section>

        <div className={styles.detailColumn}>
          {detailQuery.isLoading && <p role="status">正在读取对话详情…</p>}
          {detailQuery.isError && (
            <p role="alert">
              无法读取对话详情。
              <button type="button" className="button button-secondary" onClick={() => void detailQuery.refetch()}>
                重试
              </button>
            </p>
          )}
          {detailQuery.data ? (
            <ConversationDetail record={detailQuery.data} />
          ) : (
            !detailQuery.isLoading && !detailQuery.isError && (
              <section className="surface"><p className={styles.hint}>选择一个对话查看轮次、证据、试算与决策详情。</p></section>
            )
          )}
        </div>
      </div>

      <section className={`surface ${styles.proposals}`} aria-label="AI 提案列表">
        <h2>AI 提案（{proposalsQuery.data?.proposals.length ?? 0}）</h2>
        {proposalsQuery.isLoading ? (
          <p role="status">正在读取提案记录…</p>
        ) : proposalsQuery.data && proposalsQuery.data.proposals.length > 0 ? (
          <div className={styles.proposalList}>
            {proposalsQuery.data.proposals.map((proposal) => (
              <ProposalSummary key={proposal.id} proposal={proposal} />
            ))}
          </div>
        ) : (
          <p className={styles.hint}>还没有 AI 提案记录。</p>
        )}
      </section>
    </div>
  );
}
