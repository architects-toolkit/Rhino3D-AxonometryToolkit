// Syncs the changesets-managed version from package.json into the .NET
// versioning file (Directory.Build.props). Run by the changesets version
// workflow; also used by CI with --check to fail when the files drift apart.
//
// The yak package manifest is deliberately NOT synced: yak-package/manifest.yml
// is a template whose {{VERSION}} placeholder is substituted at packaging time
// by the release-yak workflow, using the release tag as the version source.
// Writing a literal version into the template would break that substitution
// contract, so --check instead verifies the placeholder stays intact.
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

// Guard the yak manifest substitution contract: the template must keep its
// {{VERSION}} placeholder so the release-yak workflow can substitute the
// release tag version at packaging time.
const yakManifestPath = 'yak-package/manifest.yml';
if (existsSync(yakManifestPath)) {
  const manifest = readFileSync(yakManifestPath, 'utf8');
  if (!manifest.includes('version: {{VERSION}}')) {
    console.error(
      `error: ${yakManifestPath} must keep the 'version: {{VERSION}}' placeholder;` +
        ' the release-yak workflow substitutes it at packaging time',
    );
    failures++;
  } else {
    console.log('ok: yak manifest placeholder intact');
  }
}

if (failures > 0) process.exit(1);
