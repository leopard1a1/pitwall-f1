import { useMemo, useState } from "react";
import type { GameTitle, TrackDto } from "../api/contracts";

function normalize(value: string): string {
  return value
    .normalize("NFKD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[\s·\-–—_（）()]/g, "");
}

export function trackMatches(track: TrackDto, query: string): boolean {
  const needle = normalize(query);
  if (!needle) return true;
  return [track.name, track.originalName, track.grandPrix, track.country, track.city, ...track.aliases]
    .some((field) => normalize(field).includes(needle));
}

export function TrackSelector({
  id,
  game,
  trackName,
  tracks,
  onChange,
  onSearchChange,
  searchQuery,
  label = "赛道",
  labelClassName = "field",
  selectClassName = "select",
  disabled = false,
}: {
  id: string;
  game: GameTitle;
  trackName: string | null;
  tracks: TrackDto[];
  onChange: (trackName: string) => void;
  onSearchChange?: (query: string) => void;
  searchQuery?: string;
  label?: string;
  labelClassName?: string;
  selectClassName?: string;
  disabled?: boolean;
}) {
  const [localQuery, setLocalQuery] = useState("");
  const query = searchQuery ?? localQuery;
  const setQuery = onSearchChange ?? setLocalQuery;
  const searchable = game === "F1_23";
  const filtered = useMemo(() => {
    if (!searchable || !query.trim()) return tracks;
    return tracks.filter((track) => trackMatches(track, query));
  }, [searchable, query, tracks]);
  const selected = tracks.find((track) => track.name === trackName) ?? null;
  const selectValue = filtered.some((track) => track.name === trackName) ? (trackName ?? "") : "";
  const scheduled = filtered.filter((track) => !track.isAdditional);
  const additional = filtered.filter((track) => track.isAdditional);

  const option = (track: TrackDto) => (
    <option key={track.id} value={track.name}>
      {track.name}
    </option>
  );

  return (
    <div className="track-selector">
      {searchable && (
        <label className="field" htmlFor={`${id}-search`}>
          <span>搜索赛道</span>
          <input
            id={`${id}-search`}
            className="input"
            type="search"
            value={query}
            placeholder="中文名、英文名、分站或别名"
            onChange={(event) => setQuery(event.target.value)}
            disabled={disabled}
            autoComplete="off"
          />
        </label>
      )}
      <label className={labelClassName} htmlFor={id}>
        <span>{label}</span>
        <select
          id={id}
          className={selectClassName}
          value={selectValue}
          onChange={(event) => onChange(event.target.value)}
          disabled={disabled}
          aria-describedby={`${id}-context`}
        >
          {selectValue === "" && (
            <option value="" disabled hidden>
              请选择赛道
            </option>
          )}
          {searchable ? (
            <>
              <optgroup label="赛历赛道">{scheduled.map(option)}</optgroup>
              {additional.length > 0 && <optgroup label="附加赛道">{additional.map(option)}</optgroup>}
            </>
          ) : (
            tracks.map(option)
          )}
        </select>
      </label>
      <div id={`${id}-context`} className="track-selector-context">
        {searchable && query.trim() && (
          <span role="status">匹配 {filtered.length} 条赛道</span>
        )}
        {trackName === null ? (
          <span role="status">请选择当前游戏的赛道</span>
        ) : selected ? (
          <>
            <span>
              {selected.originalName || selected.name} · {selected.grandPrix}
            </span>
            {selected.isAdditional && <span className="badge warn">附加</span>}
          </>
        ) : null}
        {searchable && query.trim() && filtered.length === 0 && (
          <span role="status">没有匹配的赛道</span>
        )}
      </div>
    </div>
  );
}
