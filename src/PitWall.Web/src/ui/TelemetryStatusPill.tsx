import type { TelemetryStatusDto } from "../api/contracts";

export function telemetryPill(status: Pick<TelemetryStatusDto, "receiving" | "connectionState">): {
  text: string;
  className: string;
} {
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
}: {
  status: Pick<TelemetryStatusDto, "receiving" | "connectionState">;
}) {
  const pill = telemetryPill(status);
  return (
    <span className={pill.className} aria-label={`数据连接状态：${pill.text}`}>
      <span className="status-dot" aria-hidden="true" />
      {pill.text}
    </span>
  );
}

