// Fetches only the package closure needed by the test projects into a local NuGet source.
// This keeps restore independent of machine-wide NuGet settings and works in offline CI caches.
import { createWriteStream } from "node:fs";
import { mkdir, stat } from "node:fs/promises";
import { Readable } from "node:stream";
import { pipeline } from "node:stream/promises";

const roots = [
  ["Microsoft.NET.Test.Sdk", "17.14.1"],
  ["xunit", "2.9.3"],
  ["xunit.runner.visualstudio", "3.1.5"],
];
const output = ".tools/nuget-source";
await mkdir(output, { recursive: true });

const flat = "https://api.nuget.org/v3-flatcontainer";
const seen = new Set();

function compare(a, b) {
  const pa = a.split(/[.-]/).slice(0, 3).map(Number);
  const pb = b.split(/[.-]/).slice(0, 3).map(Number);
  for (let i = 0; i < 3; i++) {
    if ((pa[i] ?? 0) !== (pb[i] ?? 0)) return (pa[i] ?? 0) - (pb[i] ?? 0);
  }
  return a.localeCompare(b);
}

async function text(url) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${response.status} ${url}`);
  return response.text();
}

async function resolveVersion(id, range) {
  if (/^\d+\.\d+\.\d+(?:[-+][A-Za-z0-9.-]+)?$/.test(range)) return range;
  const versions = JSON.parse(await text(`${flat}/${id.toLowerCase()}/index.json`)).versions
    .filter(v => !v.includes("-"));
  const min = range.match(/\d+(?:\.\d+){1,3}/)?.[0] ?? "0.0.0";
  const exclusive = range.startsWith("(");
  const selected = versions.find(v => exclusive ? compare(v, min) > 0 : compare(v, min) >= 0);
  if (!selected) throw new Error(`No version for ${id} ${range}`);
  return selected;
}

async function download(id, version) {
  const key = `${id.toLowerCase()}/${version}`;
  if (seen.has(key)) return;
  seen.add(key);
  const lower = id.toLowerCase();
  const target = `${output}/${lower}.${version}.nupkg`;
  try {
    await stat(target);
  } catch {
    const response = await fetch(`${flat}/${lower}/${version}/${lower}.${version}.nupkg`);
    if (!response.ok || !response.body) throw new Error(`${response.status} downloading ${key}`);
    await pipeline(Readable.fromWeb(response.body), createWriteStream(target));
  }

  const nuspec = await text(`${flat}/${lower}/${version}/${lower}.nuspec`);
  const deps = [...nuspec.matchAll(/<dependency\s+id="([^"]+)"\s+version="([^"]+)"/g)];
  for (const [, depId, range] of deps) {
    const depVersion = await resolveVersion(depId, range);
    await download(depId, depVersion);
  }
  console.log(`${key} (${deps.length} direct dependencies)`);
}

for (const [id, version] of roots) await download(id, version);
console.log(`Fetched ${seen.size} packages into ${output}`);
