export type IconName =
  | "dashboard"
  | "prepare"
  | "history"
  | "profile"
  | "garage"
  | "settings"
  | "engineer"
  | "chevron"
  | "close"
  | "warning"
  | "check"
  | "data"
  | "track"
  | "strategy"
  | "live"
  | "help";

const paths: Record<IconName, string[]> = {
  dashboard: [
    "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z",
  ],
  prepare: [
    "M4 6h10M18 6h2M4 12h2M10 12h10M4 18h7M15 18h5",
    "M14 4v4M8 10v4M12 16v4",
  ],
  history: [
    "M3 12a9 9 0 1 0 3-6.7", "M3 4v5h5", "M12 7v5l3 2",
  ],
  profile: [
    "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8Z", "M4 21a8 8 0 0 1 16 0",
  ],
  garage: [
    "M3 20V9l9-5 9 5v11", "M7 20v-7h10v7", "M7 16h10",
  ],
  settings: [
    "M12 15.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7Z",
    "M19.4 15a1.7 1.7 0 0 0 .34 1.87l.06.06-2.83 2.83-.06-.06a1.7 1.7 0 0 0-1.87-.34 1.7 1.7 0 0 0-1.04 1.56V21h-4v-.08A1.7 1.7 0 0 0 8.96 19.36a1.7 1.7 0 0 0-1.87.34l-.06.06-2.83-2.83.06-.06A1.7 1.7 0 0 0 4.6 15a1.7 1.7 0 0 0-1.56-1.04H3v-4h.08A1.7 1.7 0 0 0 4.64 8.96a1.7 1.7 0 0 0-.34-1.87l-.06-.06 2.83-2.83.06.06a1.7 1.7 0 0 0 1.87.34A1.7 1.7 0 0 0 10.04 3H10V3h4v.08a1.7 1.7 0 0 0 1.04 1.56 1.7 1.7 0 0 0 1.87-.34l.06-.06 2.83 2.83-.06.06a1.7 1.7 0 0 0-.34 1.87A1.7 1.7 0 0 0 20.92 10H21v4h-.08A1.7 1.7 0 0 0 19.4 15Z",
  ],
  engineer: [
    "M4 5h16v11H9l-5 4z", "M8 10h1M12 10h1M16 10h1",
  ],
  chevron: ["M9 6l6 6-6 6"],
  close: ["M6 6l12 12M18 6 6 18"],
  warning: ["M12 3 2.5 20h19z", "M12 9v5M12 17h.01"],
  check: ["M4 12l5 5L20 6"],
  data: ["M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3Z", "M4 6v6c0 1.7 3.6 3 8 3s8-1.3 8-3V6", "M4 12v6c0 1.7 3.6 3 8 3s8-1.3 8-3v-6"],
  track: [
    "M5 19c-2-3 1-6 3-8s5-5 8-5c3 0 4 2 3 4-1 3-4 4-4 6 0 2 2 3 3 2",
    "M7 7l10 10",
  ],
  strategy: [
    "M4 5h16v14H4z",
    "M8 9h8M8 13h5M8 17h8",
  ],
  live: [
    "M3 12h4l2-6 4 12 2-6h6",
  ],
  help: [
    "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18Z",
    "M9.5 9a2.5 2.5 0 1 1 4.2 1.8c-1 .8-1.7 1.2-1.7 2.7",
    "M12 17h.01",
  ],
};

interface IconProps {
  name: IconName;
  size?: number;
  className?: string;
}

export function Icon({ name, size = 20, className }: IconProps) {
  return (
    <svg
      className={className}
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.7"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {paths[name].map((path) => (
        <path key={path} d={path} />
      ))}
    </svg>
  );
}
