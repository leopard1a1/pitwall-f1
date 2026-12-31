import { Link } from "react-router-dom";
import type { GameTitle } from "../api/contracts";
import { gameLabel } from "../telemetry/presentation";
import { SetupWorkbench } from "./SetupWorkbench";

export function SetupPage({
  isHost,
  csrfToken,
  game,
}: {
  isHost: boolean;
  csrfToken: string;
  game: GameTitle;
}) {
  return (
    <div className="page">
      <div className="page-head">
        <div>
          <span className="eyebrow">SETUP WORKSHOP · F1 SERIES UNIFIED CATALOG</span>
          <div className="page-title">
            <h1>调教工作台</h1>
            <span className="chip warn">F1 系列 · 21 项</span>
          </div>
          <div className="page-sub">
            {gameLabel(game)} 使用 F1 系列统一 21 项调教目录，可手动填写当前值、锁定、生成、保存、测试与校准；
            PitWall 不向游戏发送指令。合法离散步进尚未实机核对，当前为临时步进。
          </div>
        </div>
        <div className="page-actions">
          <Link to="/tracks" className="btn">
            赛道情报
          </Link>
          <Link to="/data?section=records&view=garage" className="btn">
            调教库与车辆性能
          </Link>
          <a href="#setup-tests" className="btn btn-ghost">
            实际测试与校准
          </a>
        </div>
      </div>

      <SetupWorkbench isHost={isHost} csrfToken={csrfToken} game={game} />
    </div>
  );
}
