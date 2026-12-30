import type { BootstrapResponse } from "../api/contracts";
import { useDisclaimer } from "../api/queries";
import { BrandMark } from "./BrandMark";
import { DisclaimerText } from "./DisclaimerText";
import styles from "./SecurityModal.module.css";

export function RemoteWaiting({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const disclaimer = useDisclaimer();
  return (
    <main className={styles.backdrop}>
      <section className={styles.panel} aria-labelledby="remote-waiting-title">
        <div className={styles.inlineBrand}>
          <BrandMark large />
        </div>
        <p className={styles.waiting}>等待主机确认使用前须知</p>
        <h1 className={styles.title} id="remote-waiting-title">
          请在主机上完成确认
        </h1>
        <p className={styles.lead}>
          当前设备通过局域网访问 PitWall。运行 PitWall 的电脑需要先完整阅读并确认免责声明；确认后，本页会自动进入驾驶台。LAN 设备不能代替主机确认或退出程序。
        </p>
        <details className={styles.details} open>
          <summary>只读完整免责声明</summary>
          <div className={styles.detailsBody}>
            {disclaimer.isLoading && <p>正在读取完整声明…</p>}
            {disclaimer.isError && <p role="alert">完整声明暂时无法读取，请稍后刷新页面。</p>}
            {disclaimer.data && <DisclaimerText document={disclaimer.data} />}
          </div>
        </details>
        <p className={styles.message}>
          版本 {bootstrap.appVersion} · 此页面不提供语音、端口、AI 密钥或数据目录设置。
        </p>
      </section>
    </main>
  );
}

