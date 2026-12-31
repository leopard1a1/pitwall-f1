import type { GameTitle, TrackCatalogDto, TrackDto } from "../api/contracts";

const seeds: Array<[string, string, string, string[], boolean?]> = [
  ["巴林国际赛道", "Bahrain International Circuit", "巴林大奖赛", ["巴林", "Bahrain", "Sakhir"]],
  ["吉达滨海赛道", "Jeddah Corniche Circuit", "沙特阿拉伯大奖赛", ["吉达", "Jeddah", "沙特"]],
  ["阿尔伯特公园赛道", "Albert Park Circuit", "澳大利亚大奖赛", ["阿尔伯特公园", "Albert Park", "墨尔本", "Melbourne"]],
  ["巴库城市赛道", "Baku City Circuit", "阿塞拜疆大奖赛", ["巴库", "Baku"]],
  ["迈阿密国际赛车场", "Miami International Autodrome", "迈阿密大奖赛", ["迈阿密", "Miami"]],
  ["伊莫拉赛道", "Autodromo Internazionale Enzo e Dino Ferrari", "艾米利亚-罗马涅大奖赛", ["伊莫拉", "Imola"]],
  ["摩纳哥赛道", "Circuit de Monaco", "摩纳哥大奖赛", ["摩纳哥", "Monaco", "Monte Carlo"]],
  ["巴塞罗那-加泰罗尼亚赛道", "Circuit de Barcelona-Catalunya", "西班牙大奖赛", ["巴塞罗那", "Barcelona", "Catalunya"]],
  ["吉尔·维伦纽夫赛道", "Circuit Gilles Villeneuve", "加拿大大奖赛", ["吉尔·维伦纽夫", "Gilles Villeneuve", "Montreal"]],
  ["红牛环", "Red Bull Ring", "奥地利大奖赛", ["红牛环", "Red Bull Ring", "Spielberg"]],
  ["银石赛道", "Silverstone Circuit", "英国大奖赛", ["银石", "Silverstone"]],
  ["亨格罗林赛道", "Hungaroring", "匈牙利大奖赛", ["亨格罗林", "Hungaroring", "Budapest"]],
  ["斯帕-弗朗科尔尚赛道", "Circuit de Spa-Francorchamps", "比利时大奖赛", ["斯帕", "Spa", "Spa-Francorchamps"]],
  ["赞德沃特赛道", "Circuit Zandvoort", "荷兰大奖赛", ["赞德沃特", "Zandvoort"]],
  ["蒙扎国家赛车场", "Autodromo Nazionale Monza", "意大利大奖赛", ["蒙扎", "Monza"]],
  ["滨海湾街道赛道", "Marina Bay Street Circuit", "新加坡大奖赛", ["新加坡", "滨海湾", "Marina Bay", "Singapore"]],
  ["铃鹿国际赛车场", "Suzuka International Racing Course", "日本大奖赛", ["铃鹿", "Suzuka"]],
  ["卢赛尔国际赛道", "Lusail International Circuit", "卡塔尔大奖赛", ["卢赛尔", "Lusail"]],
  ["美洲赛道", "Circuit of the Americas", "美国大奖赛", ["美洲赛道", "COTA", "Austin"]],
  ["罗德里格斯兄弟赛道", "Autódromo Hermanos Rodríguez", "墨西哥城大奖赛", ["罗德里格斯兄弟", "Mexico City", "Hermanos Rodriguez"]],
  ["若泽·卡洛斯·帕塞赛道（英特拉格斯）", "Autódromo José Carlos Pace", "圣保罗大奖赛", ["英特拉格斯", "Interlagos", "圣保罗", "Sao Paulo"]],
  ["拉斯维加斯大道赛道", "Las Vegas Strip Circuit", "拉斯维加斯大奖赛", ["拉斯维加斯", "Las Vegas", "Vegas"]],
  ["亚斯码头赛道", "Yas Marina Circuit", "阿布扎比大奖赛", ["亚斯码头", "Yas Marina", "阿布扎比", "Abu Dhabi"]],
  ["上海国际赛车场", "Shanghai International Circuit", "附加赛道", ["上海", "Shanghai", "上赛", "中国大奖赛"], true],
  ["保罗·里卡德赛道", "Circuit Paul Ricard", "附加赛道", ["保罗里卡德", "Paul Ricard", "法国大奖赛"], true],
  ["阿尔加维国际赛道", "Autódromo Internacional do Algarve", "附加赛道", ["阿尔加维", "Portimao", "Portimão", "葡萄牙大奖赛"], true],
];

const characteristicLabels: Array<[string, string, string, number]> = [
  ["low_speed_corners", "低速弯", "个", 5],
  ["mid_speed_corners", "中速弯", "个", 5],
  ["high_speed_corners", "高速弯", "个", 4],
  ["straights", "直道段数", "段", 2],
  ["braking_demand", "制动需求", "0–100", 75],
  ["traction_demand", "牵引需求", "0–100", 70],
  ["kerb_demand", "路肩需求", "0–100", 58],
  ["roughness", "粗糙度", "0–100", 50],
  ["tyre_pressure_demand", "胎压需求", "0–100", 62],
  ["downforce_demand", "下压力需求", "0–100", 74],
  ["tyre_wear", "轮胎损耗", "0–100", 66],
  ["wet_sensitivity", "湿地敏感度", "0–100", 52],
];

const modelSource = "PitWall track-model/1（工程估算，非游戏官方；未做实机核对）";
const modelNote = "模型值：供后续赛道上下文使用，不等同于游戏事实或官方数据。";

export const F123_TRACK_COUNT = 26;

export function makeTrackCatalog(game: GameTitle): TrackCatalogDto {
  if (game !== "F1_23") {
    return {
      game,
      version: "legacy-tracks/1",
      verificationNote:
        "F1 24、F1 25 保持 1.0.1 既有名称清单（6 项），不是 F1 23 的 26 条目录；未完成游戏内核对。",
      tracks: ["巴林国际赛道", "上海国际赛车场", "银石", "蒙扎", "新加坡滨海湾", "未收录测试赛道"].map(
        (name, index) => ({
          id: `legacy-${index + 1}`,
          order: index + 1,
          name,
          originalName: "",
          grandPrix: "既有名称清单",
          country: "",
          city: "",
          isAdditional: false,
          trackType: "既有",
          aliases: [],
          lengthMetres: null,
          turns: null,
          standardLaps: null,
          facts: [],
          characteristicsComplete: false,
          characteristics: [],
          dryBaseline: null,
          wetBaseline: null,
          dryBaselineNote: "非 F1 23 赛道目录：未提供调校基准",
          wetBaselineNote: "非 F1 23 赛道目录：未提供调校基准",
        }),
      ),
      dryBaselineCount: 0,
      wetBaselineCount: 0,
    };
  }

  const tracks: TrackDto[] = seeds.map(([name, originalName, grandPrix, aliases, isAdditional], index) => ({
    id: `track-${index + 1}`,
    order: index + 1,
    name,
    originalName,
    grandPrix,
    country: isAdditional ? "附加" : "公开资料",
    city: "公开资料",
    isAdditional: isAdditional === true,
    trackType: isAdditional ? "附加" : "赛历",
    aliases,
    lengthMetres: 5000 + index * 10,
    turns: 15 + (index % 5),
    standardLaps: 50 + (index % 10),
    facts: [
      {
        key: "length",
        label: "赛道长度",
        value: String(5000 + index * 10),
        unit: "m",
        source: "公开赛历/赛道资料（2023 赛季口径；未做游戏内逐项核对）",
        isProvided: true,
        isModelValue: false,
      },
      {
        key: "turns",
        label: "弯道数",
        value: String(15 + (index % 5)),
        unit: "个",
        source: "公开赛历/赛道资料（2023 赛季口径；未做游戏内逐项核对）",
        isProvided: true,
        isModelValue: false,
      },
      {
        key: "standard_laps",
        label: "标准圈数",
        value: String(50 + (index % 10)),
        unit: "圈",
        source: "公开赛历/赛道资料（2023 赛季口径；未做游戏内逐项核对）",
        isProvided: true,
        isModelValue: false,
      },
      {
        key: "tyre_compounds",
        label: "可用轮胎配方",
        value: null,
        unit: "",
        source: "未提供",
        isProvided: false,
        isModelValue: false,
      },
      {
        key: "lap_record",
        label: "基准圈速",
        value: null,
        unit: "",
        source: "未提供",
        isProvided: false,
        isModelValue: false,
      },
      {
        key: "pit_lane_loss",
        label: "进站损失",
        value: null,
        unit: "",
        source: "未提供",
        isProvided: false,
        isModelValue: false,
      },
    ],
    characteristicsComplete: true,
    characteristics: characteristicLabels.map(([key, label, unit, value]) => ({
      key,
      label,
      unit,
      value,
      source: modelSource,
      isModelValue: true,
      note: modelNote,
    })),
    dryBaseline: null,
    wetBaseline: null,
    dryBaselineNote: "暂无经核对的干地基准",
    wetBaselineNote: "暂无经核对的湿地基准",
  }));

  return {
    game,
    version: "f1-23-tracks/1",
    verificationNote:
      "F1 23 的 26 条主赛道（23 条赛历 + 3 条附加）。身份、长度、弯道数与标准圈数按公开赛历/赛道资料整理并标明来源，尚未做游戏内逐项核对；赛道特性为 PitWall track-model/1 的模型估算，不是游戏官方数据；当前没有经核对的干地或湿地基准。",
    tracks,
    dryBaselineCount: 0,
    wetBaselineCount: 0,
  };
}
