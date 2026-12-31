import fs from "node:fs";
import path from "node:path";

export const DOCUMENT_STATUSES = new Set(["executable", "partial", "documentary"]);
const IGNORED_DIRECTORIES = new Set([".git", ".tools", "node_modules", "dist", "bin", "obj"]);

export function toPosixPath(value) {
  return value.replaceAll("\\", "/").replace(/^\.\//, "");
}

function issue(code, message) {
  return { code, message };
}

function collectFiles(workspaceRoot, rule) {
  const root = path.resolve(workspaceRoot);
  const base = path.resolve(root, rule.directory);
  if (base !== root && !base.startsWith(root + path.sep)) {
    throw new Error(`扫描目录越界：${rule.directory}`);
  }
  if (!fs.existsSync(base) || !fs.statSync(base).isDirectory()) {
    throw new Error(`扫描目录不存在或不是目录：${rule.directory}`);
  }

  const extensions = new Set((rule.extensions ?? []).map((item) => item.toLowerCase()));
  const found = [];
  const visit = (directory) => {
    for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
      const absolute = path.join(directory, entry.name);
      if (entry.isDirectory()) {
        if (rule.recursive === true && !IGNORED_DIRECTORIES.has(entry.name)) {
          visit(absolute);
        }
      } else if (entry.isFile() && extensions.has(path.extname(entry.name).toLowerCase())) {
        found.push(toPosixPath(path.relative(root, absolute)));
      }
    }
  };
  visit(base);
  return found;
}

export function discoverDocuments(workspaceRoot, inventory) {
  const documents = new Set();
  for (const rule of inventory.scan?.directories ?? []) {
    for (const file of collectFiles(workspaceRoot, rule)) {
      documents.add(file);
    }
  }
  return [...documents].sort();
}

export function validateInventory(documents, inventory) {
  const issues = [];
  if (inventory.schemaVersion !== 1) {
    issues.push(issue("inventory-schema", "documents.json 的 schemaVersion 必须为 1"));
  }

  const entries = new Map();
  for (const entry of inventory.entries ?? []) {
    const document = toPosixPath(entry.path ?? "");
    if (!document) {
      issues.push(issue("invalid-document-entry", "存在缺少 path 的文档登记项"));
      continue;
    }
    if (entries.has(document)) {
      issues.push(issue("duplicate-document-entry", `重复登记文档：${document}`));
    }
    entries.set(document, entry);
  }

  const discovered = new Set(documents);
  for (const document of discovered) {
    if (!entries.has(document)) {
      issues.push(issue("unregistered-document", `发现未登记文档：${document}`));
    }
  }
  for (const document of entries.keys()) {
    if (!discovered.has(document)) {
      issues.push(issue("missing-document", `登记文档不在扫描结果中：${document}`));
    }
  }

  for (const [document, entry] of entries) {
    if (!entry.kind) {
      issues.push(issue("missing-document-kind", `文档缺少 kind：${document}`));
    }
    if (!DOCUMENT_STATUSES.has(entry.status)) {
      issues.push(issue("invalid-document-status", `文档状态无效：${document} -> ${entry.status}`));
    }
    if (entry.status !== "executable") {
      const rationale = inventory.reasons?.[entry.rationale];
      if (!entry.rationale || !rationale) {
        issues.push(issue("missing-rationale", `非完全自动化文档缺少有效 rationale：${document}`));
      }
    }
  }

  return issues;
}

export function validateContracts(data, inventory, documents, options) {
  const issues = [];
  const lintIds = options.lintIds ?? new Set();
  const checkFile = options.checkFile ?? (() => []);
  const entries = new Map((inventory.entries ?? []).map((entry) => [toPosixPath(entry.path), entry]));
  const discovered = new Set(documents);
  const contractIds = new Set();
  const referencedDocuments = new Set();

  if (data.schemaVersion !== 1) {
    issues.push(issue("contract-schema", "contracts.json 的 schemaVersion 必须为 1"));
  }

  for (const contract of data.contracts ?? []) {
    const id = contract.id ?? "<missing-id>";
    if (!/^[A-Z0-9]+(?:-[A-Z0-9]+)*$/.test(id)) {
      issues.push(issue("invalid-contract-id", `契约 ID 无效：${id}`));
    }
    if (contractIds.has(id)) {
      issues.push(issue("duplicate-contract-id", `契约 ID 重复：${id}`));
    }
    contractIds.add(id);

    if (typeof contract.invariant !== "string" || contract.invariant.trim().length === 0) {
      issues.push(issue("missing-invariant", `契约缺少 invariant：${id}`));
    }

    if (!Array.isArray(contract.sources) || contract.sources.length === 0) {
      issues.push(issue("missing-contract-source", `契约缺少来源文档：${id}`));
    }
    for (const source of contract.sources ?? []) {
      const document = toPosixPath(source);
      referencedDocuments.add(document);
      const entry = entries.get(document);
      if (!discovered.has(document) || !entry) {
        issues.push(issue("contract-source-missing", `${id} 的来源文档未登记：${document}`));
      } else if (entry.status === "documentary") {
        issues.push(issue("contract-source-not-enforced", `${id} 引用了标记为 documentary 的文档：${document}`));
      }
    }

    const checks = Array.isArray(contract.checks) ? contract.checks : [];
    if (checks.length === 0) {
      issues.push(issue("missing-contract-check", `契约没有可执行检查：${id}`));
    }
    let enforceable = 0;
    for (const check of checks) {
      if (check.kind === "lint") {
        enforceable += 1;
        if (!lintIds.has(check.id)) {
          issues.push(issue("unknown-lint", `${id} 引用了未实现的 Lint：${check.id}`));
        }
      } else if (check.kind === "dotnet-test" || check.kind === "web-test") {
        enforceable += 1;
        if (!check.file || !check.symbol) {
          issues.push(issue("incomplete-test-reference", `${id} 的测试引用缺少 file 或 symbol`));
          continue;
        }
        for (const message of checkFile(check.file, check.symbol, `${id} ${check.kind}`)) {
          issues.push(issue("missing-check-target", message));
        }
      } else {
        issues.push(issue("unknown-check-kind", `${id} 含未知检查类型：${check.kind}`));
      }
    }
    if (checks.length > 0 && enforceable === 0) {
      issues.push(issue("contract-not-enforceable", `契约没有测试或 Lint 检查：${id}`));
    }

    for (const type of contract.types ?? []) {
      if (!type.file || !type.symbol) {
        issues.push(issue("incomplete-type-reference", `${id} 的类型引用缺少 file 或 symbol`));
        continue;
      }
      for (const message of checkFile(type.file, type.symbol, `${id} type`)) {
        issues.push(issue("missing-type-target", message));
      }
    }
  }

  for (const [document, entry] of entries) {
    if (entry.status !== "documentary" && !referencedDocuments.has(document)) {
      issues.push(issue("enforced-document-without-contract", `声明为 ${entry.status} 的文档没有契约引用：${document}`));
    }
  }

  return issues;
}

export function checkAiEntry(content, options) {
  const issues = [];
  const nonEmptyLines = content.split(/\r?\n/).filter((line) => line.trim().length > 0).length;
  if (nonEmptyLines > (options.maxNonEmptyLines ?? 16)) {
    issues.push(`入口文件超过 ${options.maxNonEmptyLines} 个非空行（实际 ${nonEmptyLines}）`);
  }
  for (const token of options.requiredTokens ?? []) {
    if (!content.includes(token)) {
      issues.push(`入口文件缺少机器入口标记：${token}`);
    }
  }
  return issues;
}

export function findVersionMismatches(observations) {
  return observations
    .filter((item) => item.value !== item.expected)
    .map((item) => `${item.source} 版本为 ${item.value}，期望 ${item.expected}`);
}

export function validateAcceptanceMap(markdown, expected) {
  const issues = [];
  const lines = markdown.split(/\r?\n/);
  const start = lines.findIndex((line) => /^##\s+2\./.test(line));
  const end = lines.findIndex((line, index) => index > start && /^##\s+3\./.test(line));
  if (start < 0 || end < 0) {
    return { issues: [issue("acceptance-map-sections", "未找到验收映射的“## 2.”与“## 3.”章节")], rows: [], counts: {} };
  }

  const rows = [];
  for (const line of lines.slice(start + 1, end)) {
    const trimmed = line.trim();
    if (!trimmed.startsWith("|")) {
      continue;
    }
    const cells = trimmed.split("|").slice(1, -1).map((cell) => cell.trim());
    if (!/^AC-[A-Z]+-\d{2,}$/.test(cells[0] ?? "")) {
      continue;
    }
    const gate = cells.slice(1).find((cell) => /^G[1-6]$/.test(cell));
    if (!gate) {
      issues.push(issue("acceptance-map-gate", `AC 行缺少有效主验收门禁：${cells[0]}`));
      continue;
    }
    rows.push({ id: cells[0], gate });
  }

  const seen = new Map();
  const counts = {};
  for (const row of rows) {
    if (seen.has(row.id)) {
      issues.push(issue("duplicate-acceptance-id", `AC 编号重复：${row.id}`));
    }
    seen.set(row.id, row.gate);
    counts[row.gate] = (counts[row.gate] ?? 0) + 1;
  }

  const expectedByGate = expected?.expectedByGate ?? {};
  for (const gate of new Set([...Object.keys(expectedByGate), ...Object.keys(counts)])) {
    if ((counts[gate] ?? 0) !== (expectedByGate[gate] ?? 0)) {
      issues.push(issue("acceptance-gate-count", `${gate} 的 AC 数量为 ${counts[gate] ?? 0}，期望 ${expectedByGate[gate] ?? 0}`));
    }
  }
  if (rows.length !== expected?.expectedTotal) {
    issues.push(issue("acceptance-total", `AC 总行为 ${rows.length}，期望 ${expected?.expectedTotal}`));
  }
  if (seen.size !== expected?.expectedTotal) {
    issues.push(issue("acceptance-unique-total", `AC 唯一编号为 ${seen.size}，期望 ${expected?.expectedTotal}`));
  }

  return { issues, rows, counts };
}
