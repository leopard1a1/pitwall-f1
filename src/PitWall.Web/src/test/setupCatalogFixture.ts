import type { GameTitle, SetupCatalogDto, SetupCatalogParameterDto } from "../api/contracts";

export const UNIFIED_CATALOG_VERSION = "f1-series-setup-unified/2";
export const UNIFIED_MODEL_VERSION = "setup-model/2";

export const coveredParameters = new Set([
  "FrontWing",
  "RearWing",
  "OnThrottleDifferential",
  "OffThrottleDifferential",
  "FrontAntiRollBar",
  "RearAntiRollBar",
  "FrontRideHeight",
  "RearRideHeight",
  "FrontBrakeDistributionPercent",
]);

function parameter(
  value: string,
  group: string,
  name: string,
  unit: string,
  decimals: number,
  minimum: number,
  maximum: number,
  step: number,
  direction: string,
  minimumLabel: string | null = null,
  maximumLabel: string | null = null,
): SetupCatalogParameterDto {
  return {
    parameter: value,
    group,
    name,
    unit,
    decimals,
    minimum,
    maximum,
    step,
    minimumLabel,
    maximumLabel,
    direction,
    reason: `${name} 的模型说明。`,
    tradeoff: `${name} 的取舍说明。`,
    stepsVerified: false,
    stepSource: "临时步进，未取得游戏实机核对证据",
  };
}

const parameters: SetupCatalogParameterDto[] = [
  parameter("FrontWing", "空气动力学", "前翼气动设置", "", 0, 0, 50, 1, "数值越大，翼片角度越大"),
  parameter("RearWing", "空气动力学", "尾翼气动设置", "", 0, 0, 50, 1, "数值越大，翼片角度越大"),
  parameter("OnThrottleDifferential", "变速箱", "油门差速器调节", "%", 0, 50, 100, 1, "50 已解锁、100 已锁定；越高越锁死"),
  parameter("OffThrottleDifferential", "变速箱", "非油门差速器调节", "%", 0, 50, 100, 1, "50 已解锁、100 已锁定；越高越锁死"),
  parameter("FrontCamber", "悬挂几何", "前轮垂直倾角", "°", 2, -3.5, -2.5, 0.01, "数值越小，负外倾越大"),
  parameter("RearCamber", "悬挂几何", "后轮垂直倾角", "°", 2, -2, -1, 0.01, "数值越小，负外倾越大"),
  parameter("FrontToe", "悬挂几何", "前轮前束", "°", 2, 0, 0.1, 0.01, "数值越大，前束角越大"),
  parameter("RearToe", "悬挂几何", "后轮前束", "°", 2, 0.1, 0.3, 0.01, "数值越大，前束角越大"),
  parameter("FrontSuspension", "悬挂", "前悬挂", "", 0, 1, 41, 1, "数值越大越硬", "软 1", "硬 41"),
  parameter("RearSuspension", "悬挂", "后悬挂", "", 0, 1, 41, 1, "数值越大越硬", "软 1", "硬 41"),
  parameter("FrontAntiRollBar", "悬挂", "前防倾杆", "", 0, 1, 21, 1, "数值越大越硬", "软 1", "硬 21"),
  parameter("RearAntiRollBar", "悬挂", "后防倾杆", "", 0, 1, 21, 1, "数值越大越硬", "软 1", "硬 21"),
  parameter("FrontRideHeight", "悬挂", "前轮车身高度", "", 0, 30, 50, 1, "数值越大，车身越高"),
  parameter("RearRideHeight", "悬挂", "后轮车身高度", "", 0, 30, 50, 1, "数值越大，车身越高"),
  parameter("BrakePressure", "刹车", "刹车压力", "%", 0, 80, 100, 1, "数值越大，最大刹车压力越大"),
  parameter("FrontBrakeDistributionPercent", "刹车", "前轮刹车分配", "%", 0, 50, 70, 1, "数值越大，前轴分配越高"),
  parameter("FrontRightTyrePressurePsi", "轮胎", "右前胎压", "psi", 1, 22, 25, 0.1, "数值越大，胎压越高"),
  parameter("FrontLeftTyrePressurePsi", "轮胎", "左前胎压", "psi", 1, 22, 25, 0.1, "数值越大，胎压越高"),
  parameter("RearRightTyrePressurePsi", "轮胎", "右后胎压", "psi", 1, 20, 23, 0.1, "数值越大，胎压越高"),
  parameter("RearLeftTyrePressurePsi", "轮胎", "左后胎压", "psi", 1, 20, 23, 0.1, "数值越大，胎压越高"),
  parameter("FuelLoadKg", "载油量", "载油量", "公斤", 0, 5, 110, 1, "数值越大，燃油质量越大"),
];

export function makeSetupCatalog(game: GameTitle): SetupCatalogDto {
  return {
    game,
    version: UNIFIED_CATALOG_VERSION,
    stepsVerified: false,
    verificationNote:
      "F1 系列（F1 23／F1 24／F1 25）统一使用 21 项目录。名称、单位、范围与显示精度按产品口径；合法离散步进尚未取得游戏实机逐项核对证据，当前为临时步进，未标记“已核对”。",
    parameters: parameters.map((item) => ({ ...item })),
  };
}
