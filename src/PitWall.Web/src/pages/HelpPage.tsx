import { Link } from "react-router-dom";
import type { BootstrapResponse, GameTelemetrySupportDto } from "../api/contracts";
import { useDisclaimer } from "../api/queries";
import { DisclaimerText } from "../ui/DisclaimerText";
import styles from "./HelpPage.module.css";

function supportKindLabel(kind: GameTelemetrySupportDto["supportKind"]): string {
  return kind === "LiveTelemetry" ? "实时遥测" : "本地方案";
}

function dateTimeText(value: string | null): string | null {
  if (!value) return null;
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return null;
  return date.toLocaleString("zh-CN", { hour12: false });
}

export function HelpPage({ bootstrap }: { bootstrap: BootstrapResponse }) {
  const disclaimer = useDisclaimer();
  const acceptedAt = dateTimeText(bootstrap.confirmation.acceptedAt);
  const currentDisclaimerVersion = disclaimer.data?.version
    ?? (disclaimer.isError ? "暂不可用" : "读取中…");

  return (
    <div className={styles.page}>
      <div className="page-head">
        <div>
          <span className="eyebrow">DISCLOSURE &amp; HELP</span>
          <div className="page-title">
            <h1>声明与帮助</h1>
            <span className="chip info">非官方粉丝工具</span>
          </div>
          <div className="page-sub">
            查看当前完整免责声明、AI 使用与隐私说明、游戏支持状态和常见问题。首次使用前需在门禁中确认同一份声明，确认后可随时在这里查看。
          </div>
        </div>
      </div>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-version-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">CURRENT STATUS</p>
            <h2 id="help-version-title">版本与确认状态</h2>
          </div>
        </div>
        <dl className={styles.metaGrid}>
          <div>
            <dt>程序版本</dt>
            <dd>{bootstrap.appVersion}</dd>
          </div>
          <div>
            <dt>免责声明确认版本</dt>
            <dd>{bootstrap.confirmation.version}</dd>
          </div>
          <div>
            <dt>当前声明版本</dt>
            <dd>{currentDisclaimerVersion}</dd>
          </div>
          <div>
            <dt>确认状态</dt>
            <dd>
              {bootstrap.confirmation.confirmed ? "已确认" : "未确认"}
              {acceptedAt && <small>确认时间：{acceptedAt}</small>}
            </dd>
          </div>
        </dl>
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-disclaimer-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">CURRENT DOCUMENT</p>
            <h2 id="help-disclaimer-title">完整免责声明</h2>
          </div>
          {disclaimer.data && (
            <span className="status-pill status-info">声明版本 {disclaimer.data.version}</span>
          )}
        </div>
        {disclaimer.isLoading && <p role="status">正在读取完整免责声明…</p>}
        {disclaimer.isError && (
          <p className={styles.error} role="alert">
            完整声明暂时无法读取。
            <button
              type="button"
              className="button button-secondary"
              onClick={() => void disclaimer.refetch()}
            >
              重试
            </button>
          </p>
        )}
        {disclaimer.data && (
          <>
            {disclaimer.data.keyPoints.length > 0 && (
              <div className={styles.keyPoints}>
                <h3>声明要点</h3>
                <ol>
                  {disclaimer.data.keyPoints.map((point) => (
                    <li key={point}>{point}</li>
                  ))}
                </ol>
              </div>
            )}
            <div className={styles.disclaimerCard}>
              <DisclaimerText document={disclaimer.data} />
            </div>
          </>
        )}
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-unofficial-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">UNOFFICIAL FAN TOOL</p>
            <h2 id="help-unofficial-title">非官方与开发辅助工具</h2>
          </div>
        </div>
        <p>
          PitWall 是非官方的粉丝辅助工具，与 Electronic Arts Inc.（EA）、Codemasters、Formula 1、FIA、各参赛车队、车手及相关权利方不存在隶属、合作、赞助或认可关系。
        </p>
        <p>
          本程序由用户借助 DeepSeek Harness 人工智能编程助手生成、修改和整理，包括页面结构、交互设计、界面文案及程序代码。DeepSeek Harness 是开发阶段使用的 AI 编程助手，不是 PitWall 的运行依赖，也不是产品运营者或游戏权利方。
        </p>
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-ai-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">ENGINEER AI</p>
            <h2 id="help-ai-title">AI 使用与隐私</h2>
          </div>
        </div>
        <p>
          工程师 AI 只做解释、问答和待确认提案；未配置或暂时不可用时，画像、调教、策略、提醒与历史完全由内置算法继续工作。
        </p>
        <p>
          当前版本中，工程师 AI 仅在你主动提问或试算时手动调用；未配置 AI 时不会调用外部服务，也不会向外部发送数据。已配置并连接外部 AI 服务时，完成当前问答所需的最小事实包会发送给该服务，并受其条款和隐私政策约束；不会默认上传全部历史或原始遥测。
        </p>
        <p>
          AI 配置仅保存在主机；API 密钥使用当前 Windows 用户的 DPAPI 加密保存、只写不回显，不写入日志、不写明文、不下发浏览器。
        </p>
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-data-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">LOCAL DATA</p>
            <h2 id="help-data-title">数据与隐私</h2>
          </div>
        </div>
        <ul className={styles.bulletList}>
          <li>所有业务资料保存在本机程序目录的 data 文件夹，不写入浏览器存储，也不使用 localStorage。</li>
          <li>AI 密钥使用当前 Windows 用户的 DPAPI 加密保存，只写不回显；换机或换用户可能无法解密，需要重填，不影响其他资料。</li>
          <li>程序不提供自动备份或一键还原；需要备份时请按下方常见问题中的手动步骤复制整个 data 文件夹。</li>
        </ul>
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-games-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">GAME SUPPORT</p>
            <h2 id="help-games-title">游戏支持状态</h2>
          </div>
        </div>
        <p>
          以下状态来自主机当前的支持目录；单项字段只代表对应记录，不代表该游戏全部场景已经过真实验证。合成帧验证、有限真实采集签认与本地方案分别如实显示。
        </p>
        <div className={styles.gameGrid}>
          {bootstrap.telemetryGames.map((game) => (
            <article
              key={game.game}
              className={styles.gameCard}
              aria-labelledby={`help-game-${game.game}`}
            >
              <header className={styles.gameHeader}>
                <h3 id={`help-game-${game.game}`}>{game.optionLabel}</h3>
                <span
                  className={`status-pill ${
                    game.liveTelemetryEnabled ? "status-ok" : "status-neutral"
                  }`}
                >
                  {supportKindLabel(game.supportKind)} ·{" "}
                  {game.liveTelemetryEnabled ? "实时已启用" : "实时未启用"}
                </span>
              </header>
              <dl className={styles.gameMeta}>
                <div>
                  <dt>支持类型（supportKind）</dt>
                  <dd>
                    {game.supportKind} · {supportKindLabel(game.supportKind)}
                  </dd>
                </div>
                <div>
                  <dt>实时遥测启用（liveTelemetryEnabled）</dt>
                  <dd>{game.liveTelemetryEnabled ? "是" : "否"}</dd>
                </div>
                <div>
                  <dt>真实采集签认（realCaptureSigned）</dt>
                  <dd>{game.realCaptureSigned ? "是" : "否"}</dd>
                </div>
                <div>
                  <dt>合成帧验证（syntheticFrameVerified）</dt>
                  <dd>{game.syntheticFrameVerified ? "是" : "否"}</dd>
                </div>
              </dl>
              <p className={styles.gameHint}>{game.hint}</p>
            </article>
          ))}
          {bootstrap.telemetryGames.length === 0 && (
            <p role="status">主机当前没有提供游戏支持目录。</p>
          )}
        </div>
      </section>

      <section className={`card pad ${styles.section}`} aria-labelledby="help-faq-title">
        <div className={styles.sectionHeader}>
          <div>
            <p className="eyebrow">FAQ</p>
            <h2 id="help-faq-title">常见问题</h2>
          </div>
        </div>
        <div className={styles.faqList}>
          <article className={styles.faqItem}>
            <h3>首次使用时为什么必须确认？</h3>
            <p>
              首次打开会在进入主界面前显示使用前须知，其中可展开完整免责声明；未点击“我已阅读并了解”不能进入主界面。确认后仍可在本页随时查看同一份声明。当前确认状态：
              {bootstrap.confirmation.confirmed ? "已确认" : "未确认"}（确认版本{" "}
              {bootstrap.confirmation.version}
              {acceptedAt ? `，确认时间 ${acceptedAt}` : ""}）。
            </p>
          </article>
          <article className={styles.faqItem}>
            <h3>数据默认保存在哪里？</h3>
            <p>
              业务资料默认保存在本机程序目录的 data 文件夹，不使用浏览器 localStorage，也不提供云备份。
              {bootstrap.isHost ? (
                <>
                  主机可在{" "}
                  <Link to="/data?section=backup">数据 → 项目与备份</Link>{" "}
                  查看实际数据目录、占用和打开目录。
                </>
              ) : (
                "实际数据目录与占用仅主机可查看。"
              )}
            </p>
          </article>
          <article className={styles.faqItem}>
            <h3>如何手动备份和恢复？</h3>
            <p>
              关闭程序后，将整个 data 文件夹复制到另一个磁盘或位置作为备份；恢复前先退出程序，把当前 data 文件夹另存为保险副本，再用备份替换到同一位置，重新启动后核对历史、方案、设置与未完成标记。程序不提供自动备份或一键还原，请勿覆盖唯一的现有副本。
              {bootstrap.isHost && (
                <>
                  {" "}
                  完整步骤见{" "}
                  <Link to="/data?section=backup">数据 → 项目与备份</Link>。
                </>
              )}
            </p>
          </article>
          <article className={styles.faqItem}>
            <h3>主机和局域网远端有什么区别？</h3>
            <p>
              主机拥有完整控制，包括端口等连接设置、AI 密钥与配置、数据目录、手动备份说明和删除确认。局域网远端保留原有查看、文字交流和受控的非破坏性操作，不能修改或访问主机专属设置，也不能执行危险删除；在数据页中，远端只会看到记录与车库分区，不会看到主机设置分区或链接。
            </p>
          </article>
        </div>
      </section>

      {bootstrap.isHost && (
        <section className={`card pad ${styles.section}`} aria-labelledby="help-host-title">
          <div className={styles.sectionHeader}>
            <div>
              <p className="eyebrow">HOST ONLY</p>
              <h2 id="help-host-title">主机设置入口</h2>
            </div>
          </div>
          <p>以下设置仅主机可见，远端设备不会显示这些入口。</p>
          <div className={styles.linkGrid}>
            <Link to="/data?section=connection" className={styles.settingLink}>
              游戏与连接
            </Link>
            <Link to="/data?section=ai&view=model" className={styles.settingLink}>
              AI 与语音
            </Link>
            <Link to="/data?section=backup" className={styles.settingLink}>
              项目与备份
            </Link>
          </div>
        </section>
      )}
    </div>
  );
}
