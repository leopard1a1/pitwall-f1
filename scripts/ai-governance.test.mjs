import assert from "node:assert/strict";
import test from "node:test";
import {
  checkAiEntry,
  findVersionMismatches,
  validateAcceptanceMap,
  validateContracts,
  validateInventory,
} from "./governance-core.mjs";

const reasons = {
  narrative: "说明性文字保留人工判断，可判定约束由契约执行。",
};

function inventory(entries) {
  return { schemaVersion: 1, reasons, entries };
}

test("inventory rejects unregistered, missing, and duplicate documents", () => {
  const data = inventory([
    { path: "a.md", kind: "adr", status: "documentary", rationale: "narrative" },
    { path: "a.md", kind: "adr", status: "documentary", rationale: "narrative" },
    { path: "gone.md", kind: "adr", status: "documentary", rationale: "narrative" },
  ]);
  const codes = validateInventory(["a.md", "new.md"], data).map((item) => item.code);

  assert.ok(codes.includes("duplicate-document-entry"));
  assert.ok(codes.includes("unregistered-document"));
  assert.ok(codes.includes("missing-document"));
});

test("partial documents need a known rationale and an enforcing contract", () => {
  const data = inventory([{ path: "a.md", kind: "adr", status: "partial", rationale: "unknown" }]);
  const inventoryIssues = validateInventory(["a.md"], data);
  const contractIssues = validateContracts(
    { schemaVersion: 1, contracts: [] },
    data,
    ["a.md"],
    { lintIds: new Set(), checkFile: () => [] },
  );

  assert.ok(inventoryIssues.some((item) => item.code === "missing-rationale"));
  assert.ok(contractIssues.some((item) => item.code === "enforced-document-without-contract"));
});

test("contracts reject unknown lints, documentary sources, and missing test symbols", () => {
  const data = inventory([
    { path: "rule.md", kind: "adr", status: "partial", rationale: "narrative" },
    { path: "history.md", kind: "evidence", status: "documentary", rationale: "narrative" },
  ]);
  const contracts = {
    schemaVersion: 1,
    contracts: [
      {
        id: "X-1",
        sources: ["rule.md", "history.md"],
        invariant: "must be executable",
        checks: [
          { kind: "lint", id: "not-implemented" },
          { kind: "dotnet-test", file: "tests/FakeTests.cs", symbol: "Missing_test" },
        ],
      },
      {
        id: "X-1",
        sources: ["rule.md"],
        invariant: "duplicate id",
        checks: [],
      },
    ],
  };
  const issues = validateContracts(contracts, data, ["rule.md", "history.md"], {
    lintIds: new Set(["implemented"]),
    checkFile: (file, symbol, label) => [`${label} 未在 ${file} 找到符号：${symbol}`],
  });
  const codes = issues.map((item) => item.code);

  assert.ok(codes.includes("unknown-lint"));
  assert.ok(codes.includes("missing-check-target"));
  assert.ok(codes.includes("contract-source-not-enforced"));
  assert.ok(codes.includes("duplicate-contract-id"));
  assert.ok(codes.includes("missing-contract-check"));
});

test("AI entry fails when it grows into a rule document or loses the command", () => {
  const options = {
    maxNonEmptyLines: 4,
    requiredTokens: ["verify-ai-contract.ps1", "contracts.json"],
  };
  const issues = checkAiEntry("run something\nline 2\nline 3\nline 4\nline 5", options);

  assert.equal(issues.length, 3);
  assert.ok(issues.some((item) => item.includes("非空行")));
  assert.equal(issues.filter((item) => item.includes("缺少机器入口标记")).length, 2);
});

test("version consistency reports the drifted source", () => {
  const issues = findVersionMismatches([
    { source: "package.json", value: "1.1.0", expected: "1.1.0" },
    { source: "app.manifest", value: "1.0.1.0", expected: "1.1.0.0" },
  ]);

  assert.equal(issues.length, 1);
  assert.match(issues[0], /app\.manifest/);
  assert.match(issues[0], /1\.0\.1\.0/);
});

test("acceptance map must have unique AC IDs and exact gate counts", () => {
  const markdown = [
    "## 2. Map",
    "",
    "| AC | Summary | Gate |",
    "|---|---|---|",
    "| AC-UI-01 | one | G1 |",
    "| AC-UI-02 | two | G1 |",
    "## 3. Next",
  ].join("\n");
  const expected = { expectedTotal: 2, expectedByGate: { G1: 2 } };

  assert.deepEqual(validateAcceptanceMap(markdown, expected).issues, []);
  const duplicate = markdown.replace("AC-UI-02", "AC-UI-01");
  const issues = validateAcceptanceMap(duplicate, expected).issues.map((item) => item.code);
  assert.ok(issues.includes("duplicate-acceptance-id"));
  assert.ok(issues.includes("acceptance-unique-total"));
  const badCount = validateAcceptanceMap(markdown, { expectedTotal: 3, expectedByGate: { G1: 3, G2: 1 } });
  assert.ok(badCount.issues.some((item) => item.message.includes("G2")));
});
