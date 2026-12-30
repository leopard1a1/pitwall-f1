import type { GameTelemetrySupportDto, TelemetryStatusDto } from "../api/contracts";

export function telemetryPill(
  status: Pick<TelemetryStatusDto, "receiving" | "connectionState">,
  support?: Pick<GameTelemetrySupportDto, "liveTelemetryEnabled">,
): {
  text: string;
  className: string;
} {
  if (support && !support.liveTelemetryEnabled) {
    return { text: "本地方案 · 未启用实时遥测", className: "status-pill status-neutral" };
  }
  if (!status.receiving) {
    return { text: "未开始接收", className: "status-pill status-neutral" };
  }
  switch (status.connectionState) {
    case "Connected":
      return { text: "正常接收", className: "status-pill status-ok" };
    case "Interrupted":
      return { text: "中断", className: "status-pill status-error" };
    case "Waiting":
    default:
      return { text: "等待数据", className: "status-pill status-warning" };
  }
}

export function TelemetryStatusPill({
  status,
  support,
}: {
  status: Pick<TelemetryStatusDto, "receiving" | "connectionState">;
  support?: Pick<GameTelemetrySupportDto, "liveTelemetryEnabled">;
}) {
  const pill = telemetryPill(status, support);
  return (
    <span className={pill.className} aria-label={`数据连接状态：${pill.text}`}>
      <span className="status-dot" aria-hidden="true" />
      {pill.text}
    </span>
  );
}
