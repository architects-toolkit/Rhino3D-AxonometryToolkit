// Syncs the changesets-managed version from package.json into the .NET
// versioning files (Directory.Build.props and, once present, the yak
// manifest.yml). Run by the changesets version workflow; also used by CI
// with --check to fail when the files drift apart.
import { readFileSync, writeFileSync, existsSync } from 'node:fs';

const version = JSON.parse(readFileSync('package.json', 'utf8')).version;
const checkOnly = process.argv.includes('--check');

let failures = 0;

function syncFile(path, pattern, replacement, label) {
  if (!existsSync(path)) {
    console.log(`skip: ${path} does not exist yet`);
    return;
  }
  const content = readFileSync(path, 'utf8');
  const match = content.match(pattern);
  if (!match) {
    console.error(`error: no version field found in ${path}`);
    failures++;
    return;
  }
  if (match[1] === version) {
    console.log(`ok: ${label} already at ${version}`);
    return;
  }
  if (checkOnly) {
    console.error(`drift: ${label} is ${match[1]}, package.json is ${version}`);
    failures++;
    return;
  }
  writeFileSync(path, content.replace(pattern, replacement(version)));
  console.log(`updated: ${label} -> ${version}`);
}

syncFile(
  'Directory.Build.props',
  /<Version>([^<]+)<\/Version>/,
  (v) => `<Version>${v}</Version>`,
  'Directory.Build.props Version',
);

syncFile(
  'manifest.yml',
  /^version:\s*(\S+)$/m,
  (v) => `version: ${v}`,
  'manifest.yml version',
);

if (failures > 0) process.exit(1);
