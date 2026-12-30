import { useState } from "react";
import type { BootstrapResponse } from "../api/contracts";
import { ApiRequestError } from "../api/client";
import { useConfirmDisclaimer, useDisclaimer, useExitApplication } from "../api/queries";
import { BrandMark } from "./BrandMark";
import { DisclaimerText } from "./DisclaimerText";
import styles from "./SecurityModal.module.css";

export function FirstRunGate({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const disclaimer = useDisclaimer();
  const confirm = useConfirmDisclaimer(bootstrap);
  const exit = useExitApplication(bootstrap);
  const [exited, setExited] = useState(false);

  const error = confirm.error ?? exit.error;
  const errorMessage =
    error instanceof ApiRequestError
      ? `${error.message} ${error.nextAction}`
      : error
        ? "操作未完成，请重试。"
        : null;

  if (exited) {
    return (
      <main className={styles.backdrop}>
        <section className={styles.panel} role="alert">
          <p className={styles.eyebrow}>PITWALL</p>
          <h1 className={styles.title}>PitWall 已退出</h1>
          <p className={styles.lead}>本机程序正在关闭，你可以关闭此页面。再次启动时会重新显示使用前须知。</p>
        </section>
      </main>
    );
  }

  return (
    <div className={styles.backdrop}>
      <section
        className={styles.panel}
        role="dialog"
        aria-modal="true"
        aria-labelledby="first-run-title"
        aria-describedby="first-run-lead"
      >
        <div className={styles.inlineBrand}>
          <BrandMark large />
        </div>
        <p className={styles.eyebrow}>确认后才会进入驾驶台</p>
        <h1 className={styles.title} id="first-run-title">
          使用前须知
        </h1>
        <p className={styles.lead} id="first-run-lead">
          PitWall 是本地运行的 F1 粉丝辅助工具。开始前，请了解以下四点。
        </p>
        <ol className={styles.points}>
          {disclaimer.data?.keyPoints.map((point, index) => (
            <li key={point}>
              <span aria-hidden="true">{String(index + 1).padStart(2, "0")}</span>
              <div>{point}</div>
            </li>
          ))}
        </ol>

        {errorMessage && (
          <p className={styles.error} role="alert">
            {errorMessage}
          </p>
        )}

        <details className={styles.details}>
          <summary>查看完整免责声明</summary>
          <div className={styles.detailsBody}>
            {disclaimer.isLoading && <p>正在读取完整声明…</p>}
            {disclaimer.isError && (
              <p role="alert">
                完整声明暂时无法读取。请重试后再确认。
                <button type="button" onClick={() => void disclaimer.refetch()}>
                  重新读取
                </button>
              </p>
            )}
            {disclaimer.data && <DisclaimerText document={disclaimer.data} />}
          </div>
        </details>

        <div className={styles.actions}>
          <button
            type="button"
            className="button button-secondary"
            onClick={() => exit.mutate(undefined, { onSuccess: () => setExited(true) })}
            disabled={exit.isPending}
          >
            {exit.isPending ? "正在退出…" : "退出 PitWall"}
          </button>
          <button
            type="button"
            className="button button-primary"
            disabled={!disclaimer.data || confirm.isPending}
            onClick={() => confirm.mutate()}
          >
            {confirm.isPending ? "正在保存确认…" : "我已阅读并了解"}
          </button>
        </div>
      </section>
    </div>
  );
}

