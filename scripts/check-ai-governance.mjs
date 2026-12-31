import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  checkAiEntry,
  discoverDocuments,
  findVersionMismatches,
  toPosixPath,
  validateAcceptanceMap,
  validateContracts,
  validateInventory,
} from "./governance-core.mjs";

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const projectRoot = path.resolve(scriptDirectory, "..");
const workspaceRoot = path.resolve(projectRoot, "..");
const jsonMode = process.argv.includes("--json");

function readText(absolutePath) {
  return fs.readFileSync(absolutePath, "utf8").replace(/^\uFEFF/, "");
}

function readJson(relativePath) {
  return JSON.parse(readText(path.join(projectRoot, relativePath)));
}

function projectFile(relativePath) {
  return path.join(projectRoot, relativePath);
}

const inventory = readJson("governance/documents.json");
const contractData = readJson("governance/contracts.json");

const lintIds = new Set([
  "documents-inventory",
  "ai-entry-bootstrap",
  "version-single-source",
  "architecture-catalog-separation",
  "acceptance-map-integrity",
]);

const fileContentCache = new Map();
function cachedText(absolutePath) {
  if (!fileContentCache.has(absolutePath)) {
    fileContentCache.set(absolutePath, readText(absolutePath));
  }
  return fileContentCache.get(absolutePath);
}

function checkFileReference(file, symbol, label) {
  const messages = [];
  const normalized = toPosixPath(file);
  if (path.isAbsolute(file) || normalized.split("/").includes("..")) {
    return [`${label} 路径必须位于项目内：${file}`];
  }
  const absolute = path.resolve(projectRoot, file);
  if (!absolute.startsWith(projectRoot + path.sep)) {
    return [`${label} 路径越界：${file}`];
  }
  if (!fs.existsSync(absolute) || !fs.statSync(absolute).isFile()) {
    return [`${label} 文件不存在：${file}`];
  }
  if (!cachedText(absolute).includes(symbol)) {
    messages.push(`${label} 未在 ${file} 找到符号：${symbol}`);
  }
  return messages;
}

function lintAiEntry() {
  const issues = [];
  const config = inventory.lintConfig?.aiEntry ?? {};
  for (const relativePath of config.paths ?? []) {
    const absolute = path.join(workspaceRoot, relativePath);
    if (!fs.existsSync(absolute)) {
      issues.push(`${relativePath} 不存在`);
      continue;
    }
    for (const message of checkAiEntry(readText(absolute), config)) {
      issues.push(`${relativePath}: ${message}`);
    }
  }
  return issues;
}

function lintVersion() {
  const issues = [];
  const observations = [];
  const declaredMatch = /<Version>\s*([^<]+?)\s*<\/Version>/.exec(
    readText(projectFile("Directory.Build.props")),
  );
  const declared = declaredMatch?.[1];
  if (!declared) {
    return ["无法从 Directory.Build.props 读取 <Version>"];
  }

  function observe(source, content, pattern, expected = declared) {
    const match = pattern.exec(content);
    const value = match?.[1] ?? "<missing>";
    observations.push({ source, value, expected });
  }

  for (const relativePath of ["package.json", "src/PitWall.Web/package.json", "tests/e2e/package.json"]) {
    const value = JSON.parse(readText(projectFile(relativePath)))?.version ?? "<missing>";
    observations.push({ source: relativePath, value, expected: declared });
  }
  observe(
    "src/PitWall.Core/DisclaimerCatalog.cs",
    readText(projectFile("src/PitWall.Core/DisclaimerCatalog.cs")),
    /public const string AppVersion = "([^"]+)"/,
  );
  observe(
    "scripts/package.ps1",
    readText(projectFile("scripts/package.ps1")),
    /\[string\]\$Version\s*=\s*"([^"]+)"/,
  );
  observe(
    "scripts/smoke-candidate.ps1",
    readText(projectFile("scripts/smoke-candidate.ps1")),
    /\[string\]\$Version\s*=\s*"([^"]+)"/,
  );
  const manifestVersion = declared.split(".").length === 3 ? `${declared}.0` : declared;
  observe(
    "src/PitWall.Desktop/app.manifest",
    readText(projectFile("src/PitWall.Desktop/app.manifest")),
    /<assemblyIdentity\s+version="([^"]+)"/,
    manifestVersion,
  );

  for (const message of findVersionMismatches(observations)) {
    issues.push(message);
  }
  const missing = observations.filter((item) => item.value === "<missing>");
  for (const item of missing) {
    issues.push(`${item.source} 未找到版本声明`);
  }
  return issues;
}

function lintArchitecture() {
  const issues = [];
  function references(projectFileRelativePath) {
    const text = readText(projectFile(projectFileRelativePath));
    return [...text.matchAll(/<ProjectReference\s+Include="([^"]+)"/g)].map((match) =>
      path.basename(match[1]).replace(/\.csproj$/i, ""),
    );
  }
  const engine = references("src/PitWall.Engine/PitWall.Engine.csproj");
  const telemetry = references("src/PitWall.Telemetry/PitWall.Telemetry.csproj");
  if (engine.includes("PitWall.Telemetry")) {
    issues.push("PitWall.Engine 不得引用 PitWall.Telemetry（产品赛道目录不能反向依赖遥测原始映射）");
  }
  if (telemetry.includes("PitWall.Engine")) {
    issues.push("PitWall.Telemetry 不得引用 PitWall.Engine（遥测映射不能依赖产品赛道目录或调校引擎）");
  }
  return issues;
}

function lintAcceptanceMap() {
  const config = inventory.lintConfig?.acceptanceMap;
  if (!config?.path) {
    return ["documents.json 缺少 lintConfig.acceptanceMap.path"];
  }
  const absolute = path.join(workspaceRoot, config.path);
  if (!fs.existsSync(absolute)) {
    return [`验收映射不存在：${config.path}`];
  }
  return validateAcceptanceMap(readText(absolute), config).issues.map(
    (item) => `${config.path}: ${item.message}`,
  );
}

const documents = discoverDocuments(workspaceRoot, inventory);
const inventoryIssues = validateInventory(documents, inventory);
const contractIssues = validateContracts(contractData, inventory, documents, {
  lintIds,
  checkFile: checkFileReference,
});

const lintIssues = {
  "documents-inventory": inventoryIssues.map((item) => `${item.code}: ${item.message}`),
  "ai-entry-bootstrap": lintAiEntry(),
  "version-single-source": lintVersion(),
  "architecture-catalog-separation": lintArchitecture(),
  "acceptance-map-integrity": lintAcceptanceMap(),
};

const statusCounts = {};
for (const entry of inventory.entries) {
  statusCounts[entry.status] = (statusCounts[entry.status] ?? 0) + 1;
}
const referenceCounts = { lint: 0, dotnetTest: 0, webTest: 0, types: 0 };
for (const contract of contractData.contracts) {
  for (const check of contract.checks ?? []) {
    if (check.kind === "lint") referenceCounts.lint += 1;
    if (check.kind === "dotnet-test") referenceCounts.dotnetTest += 1;
    if (check.kind === "web-test") referenceCounts.webTest += 1;
  }
  referenceCounts.types += contract.types?.length ?? 0;
}

const failed = inventoryIssues.length > 0
  || contractIssues.length > 0
  || Object.values(lintIssues).some((items) => items.length > 0);

const report = {
  ok: !failed,
  documents: {
    discovered: documents.length,
    registered: inventory.entries.length,
    byStatus: statusCounts,
  },
  contracts: {
    count: contractData.contracts.length,
    references: referenceCounts,
  },
  lints: Object.fromEntries(
    Object.entries(lintIssues).map(([id, issues]) => [id, { ok: issues.length === 0, issues }]),
  ),
  contractIssues,
};

if (jsonMode) {
  process.stdout.write(JSON.stringify(report, null, 2) + "\n");
} else {
  console.log("AI 规则治理检查");
  console.log(
    `文档：发现 ${report.documents.discovered}，登记 ${report.documents.registered}；`
      + `executable=${statusCounts.executable ?? 0}，partial=${statusCounts.partial ?? 0}，documentary=${statusCounts.documentary ?? 0}`,
  );
  console.log(
    `契约：${report.contracts.count}；Lint 引用 ${referenceCounts.lint}，.NET 测试引用 ${referenceCounts.dotnetTest}，`
      + `Web 测试引用 ${referenceCounts.webTest}，类型引用 ${referenceCounts.types}`,
  );
  for (const [id, result] of Object.entries(report.lints)) {
    console.log(`${result.ok ? "PASS" : "FAIL"} lint:${id}${result.ok ? "" : ` (${result.issues.length})`}`);
    for (const message of result.issues) {
      console.log(`  ${message}`);
    }
  }
  if (contractIssues.length > 0) {
    console.log(`FAIL contracts (${contractIssues.length})`);
    for (const item of contractIssues) {
      console.log(`  ${item.code}: ${item.message}`);
    }
  }
  console.log(`RESULT: ${failed ? "FAIL" : "PASS"}`);
}

process.exitCode = failed ? 1 : 0;
