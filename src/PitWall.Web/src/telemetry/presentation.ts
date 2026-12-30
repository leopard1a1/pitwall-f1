import type { GameTelemetrySupportDto, GameTitle, TelemetryStatusDto } from "../api/contracts";

export function gameLabel(game: GameTitle): string {
  return game === "F1_25" ? "F1 25" : game === "F1_24" ? "F1 24" : "F1 23";
}

export function gameSupport(
  games: readonly GameTelemetrySupportDto[],
  game: GameTitle,
): GameTelemetrySupportDto | undefined {
  return games.find((item) => item.game === game);
}

export function gameOptionLabel(
  games: readonly GameTelemetrySupportDto[],
  game: GameTitle,
): string {
  return gameSupport(games, game)?.optionLabel ?? gameLabel(game);
}

export function emptyTelemetry(): TelemetryStatusDto {
  return {
    receiving: false,
    game: "F1_25",
    connectionState: "Stopped",
    listenAddress: "127.0.0.1",
    port: 20777,
    lastValidAt: null,
    lastErrorAt: null,
    lastError: null,
    acceptedFrames: 0,
    rejectedFrames: 0,
    droppedFrames: 0,
    simulated: false,
    session: null,
  };
}

export function weatherLabel(weather: number | null): string {
  switch (weather) {
    case 0:
      return "晴朗";
    case 1:
      return "少云";
    case 2:
      return "阴天";
    case 3:
      return "小雨";
    case 4:
      return "大雨";
    case 5:
      return "暴雨";
    default:
      return "待识别";
  }
}

export function formatTime(value: string | null): string {
  if (!value) return "尚未收到";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "尚未收到";
  return date.toLocaleTimeString("zh-CN", { hour12: false });
}

export function formatLapMs(value: number | null): string {
  if (value === null) return "未知";
  const minutes = Math.floor(value / 60_000);
  const seconds = Math.floor((value % 60_000) / 1000);
  const millis = value % 1000;
  return minutes > 0
    ? `${minutes}:${String(seconds).padStart(2, "0")}.${String(millis).padStart(3, "0")}`
    : `${seconds}.${String(millis).padStart(3, "0")}`;
}

export function tyreLabel(compound: number | null): string {
  switch (compound) {
    case 7:
      return "雨胎（半雨）";
    case 8:
      return "雨胎（全雨）";
    case 16:
      return "C5";
    case 17:
      return "C4";
    case 18:
      return "C3";
    case 19:
      return "C2";
    case 20:
      return "C1";
    default:
      return "未知";
  }
}
