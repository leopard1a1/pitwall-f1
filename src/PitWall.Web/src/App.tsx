import { ApiRequestError } from "./api/client";
import { useBootstrap } from "./api/queries";
import { AppShell } from "./layout/AppShell";
import { BrandMark } from "./ui/BrandMark";
import { FirstRunGate } from "./ui/FirstRunGate";
import { RemoteWaiting } from "./ui/RemoteWaiting";

export function App() {
  const bootstrap = useBootstrap();

  if (bootstrap.isLoading) {
    return (
      <main className="startup-screen" aria-busy="true">
        <BrandMark large />
        <p role="status">正在读取本机设置并启动 PitWall…</p>
      </main>
    );
  }

  if (bootstrap.isError || !bootstrap.data) {
    const error = bootstrap.error;
    const message =
      error instanceof ApiRequestError
        ? `${error.message} ${error.nextAction}（关联编号：${error.correlationId}）`
        : "无法连接本机 PitWall 服务。";
    return (
      <main className="startup-screen">
        <BrandMark large />
        <h1>PitWall 暂时无法加载</h1>
        <p role="alert">{message}</p>
        <button type="button" className="button button-primary" onClick={() => void bootstrap.refetch()}>
          重新检查
        </button>
      </main>
    );
  }

  if (bootstrap.data.confirmation.required) {
    return bootstrap.data.isHost ? (
      <FirstRunGate bootstrap={bootstrap.data} />
    ) : (
      <RemoteWaiting bootstrap={bootstrap.data} />
    );
  }

  return <AppShell bootstrap={bootstrap.data} />;
}

