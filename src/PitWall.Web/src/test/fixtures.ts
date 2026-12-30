import type { DisclaimerDto } from "../api/contracts";

const fullText = [
  "PitWall 使用与免责声明",
  "",
  "1. 非官方工具。 PitWall 是非官方的粉丝辅助工具，与 Electronic Arts Inc.（EA）、Codemasters、Formula 1、FIA 及各车队、车手不存在隶属、合作、赞助或认可关系。",
  "",
  "2. AI 生成说明。 本程序由用户借助 DeepSeek Harness 人工智能编程助手生成、修改和整理；如有雷同，纯属巧合。",
  "",
  "3. 只做辅助分析，不控制游戏。 不读取游戏内存，不修改游戏文件，也不向游戏发送控制。",
  "",
  "4. 结果不保证。 所有分析、调教、策略和预测均为辅助估算，不保证提高圈速或获胜。",
  "",
  "5. AI 内容需自行判断。 AI 生成内容可能出错，计算和预测由内置算法给出。",
  "",
  "6. 遵守游戏规则。 请遵守游戏许可协议、平台规则和适用法律。",
  "",
  "7. 数据与责任。 资料默认保存在本机程序文件夹内，请自行备份，并仅在可信局域网内开放访问。",
  "",
  "首次点击“我已阅读并了解”或继续使用 PitWall，即表示你已理解以上内容。若不同意，请停止使用。",
].join("\n");

export const DisclaimerCatalogFixture: DisclaimerDto = {
  version: "1.0",
  hash: "a".repeat(64),
  title: "PitWall 使用与免责声明",
  keyPoints: [
    "非官方粉丝工具：与各权利方无隶属或合作关系。",
    "由用户借助 DeepSeek Harness 辅助生成、修改和整理，如有雷同纯属巧合。",
    "只读取正常接口并给出本地分析建议，不操作、不注入、不修改游戏。",
    "画像、调教、策略、预测和 AI 内容均不保证结果。",
  ],
  fullText,
  shortText:
    "PitWall 是非官方粉丝辅助工具；本程序由用户借助 DeepSeek Harness 辅助生成，如有雷同纯属巧合；所有分析仅供参考，不保证游戏内结果；PitWall 不会操作游戏。",
};

