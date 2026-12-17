// Tags and releases the version in the root package.json. Run by .github/workflows/release.yml (through
// changesets/action's publish-script) on every push to master that has no pending changesets, that is, after the
// "chore(release): publish" pull request is merged. Never run it by hand without --dry-run.
//
// What it does, in order, and each step is skipped when it is already done (so a rerun is safe):
//   1. reads `name` and `version` from the root package.json (the Unity package manifest);
//   2. takes the `## <version>` section of CHANGELOG.md as the release notes (fails when it is missing);
//   3. creates the tag `v<version>` on the checked-out commit and pushes it, only when the tag is absent;
//   4. creates the GitHub release `v<version>` with those notes, only when it is absent.
//
// Nothing here is specific to one package: the name and version come from package.json and the repository
// from GITHUB_REPOSITORY (set by GitHub Actions) or the `origin` remote.
//
// `--dry-run` does steps 1 and 2 for real, reports what steps 3 and 4 would do, and changes nothing.
// `--notes` prints only the release notes (for a local look). `--tag-prefix <p>` changes `v` (do not: the 3D
// games pin the packages by these tags).
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const rootDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const args = process.argv.slice(2);
const dryRun = args.includes('--dry-run');
const notesOnly = args.includes('--notes');
const prefixIndex = args.indexOf('--tag-prefix');
const tagPrefix = prefixIndex === -1 ? 'v' : args[prefixIndex + 1];

const run = (command, commandArgs, options = {}) => {
  const result = spawnSync(command, commandArgs, { cwd: rootDir, encoding: 'utf8', ...options });

  if (result.error) throw result.error;

  return result;
};

const fail = message => {
  console.error(`release: ${message}`);
  process.exit(1);
};

const readText = file => readFileSync(path.join(rootDir, file), 'utf8').replace(/^﻿/, '');

/** The body of the `## <version>` section: from its heading to the next `## ` heading or the end. */
export const releaseNotes = (changelog, version) => {
  const lines = changelog.replace(/\r\n/g, '\n').split('\n');
  const heading = new RegExp(`^##\\s+\\[?${version.replace(/[.+]/g, '\\$&')}\\]?(\\s|$)`);
  const start = lines.findIndex(line => heading.test(line));

  if (start === -1) return null;

  let end = lines.findIndex((line, index) => index > start && /^##\s/.test(line));

  if (end === -1) end = lines.length;

  return lines
    .slice(start + 1, end)
    .join('\n')
    .trim();
};

const isMain = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);

if (isMain) {
  const manifest = JSON.parse(readText('package.json'));
  const { name, version } = manifest;

  if (!name || !/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version ?? '')) {
    fail(`package.json needs a name and a semver version (got ${name} ${version}).`);
  }

  const tag = `${tagPrefix}${version}`;
  const notes = releaseNotes(readText('CHANGELOG.md'), version);

  if (!notes) {
    fail(`CHANGELOG.md has no "## ${version}" section with text. Release by merging the Changesets release pull request.`);
  }

  if (notesOnly) {
    console.log(notes);
    process.exit(0);
  }

  const repo =
    process.env.GITHUB_REPOSITORY ??
    run('git', ['remote', 'get-url', 'origin'])
      .stdout.trim()
      .replace(/^.*github\.com[:/]/, '')
      .replace(/\.git$/, '');
  const head = run('git', ['rev-parse', 'HEAD']).stdout.trim();

  // Fails instead of guessing: an empty answer from a failed ls-remote would read as "no tag".
  const remote = run('git', ['ls-remote', '--tags', 'origin', `refs/tags/${tag}`]);

  if (remote.status !== 0) fail(`git ls-remote failed (${remote.status}): ${remote.stderr.trim()}`);

  const tagIsPushed = remote.stdout.trim() !== '';
  const tagIsLocal = run('git', ['tag', '--list', tag]).stdout.trim() === tag;

  console.log(`Package ${name} ${version} in ${repo}`);
  console.log(`Tag ${tag} on ${head.slice(0, 7)}: ${tagIsPushed ? 'already on origin' : 'absent on origin'}`);
  console.log(`Release notes (${notes.split('\n').length} lines from CHANGELOG.md):\n---\n${notes}\n---`);

  let releaseExists = false;

  if (tagIsPushed && (process.env.GH_TOKEN || process.env.GITHUB_TOKEN || !dryRun)) {
    const view = run('gh', ['release', 'view', tag, '--repo', repo, '--json', 'tagName']);

    if (view.status === 0) releaseExists = true;
    else if (!/release not found/i.test(view.stderr)) {
      fail(`gh release view ${tag} failed (${view.status}): ${view.stderr.trim()}`);
    }
  }

  if (dryRun) {
    if (!tagIsPushed) console.log(`Dry run: would tag ${tag} on ${head.slice(0, 7)}, push it and create the release.`);
    else if (!releaseExists) console.log(`Dry run: ${tag} exists; would create its GitHub release if it is missing.`);
    else console.log(`Dry run: ${tag} and its release exist; nothing to do.`);

    process.exit(0);
  }

  if (!tagIsPushed) {
    // A release is the commit of the merged release pull request, whose package.json has this version.
    if (!tagIsLocal) {
      const tagged = run('git', ['tag', '-a', tag, '-m', `${name} ${version}`, head]);

      if (tagged.status !== 0) fail(`git tag failed: ${tagged.stderr.trim()}`);
    }

    const pushed = run('git', ['push', 'origin', `refs/tags/${tag}`]);

    if (pushed.status !== 0) fail(`git push of ${tag} failed: ${pushed.stderr.trim()}`);

    console.log(`New tag: ${tag}`);
  }

  if (!releaseExists) {
    const created = run(
      'gh',
      ['release', 'create', tag, '--repo', repo, '--verify-tag', '--title', tag, '--notes-file', '-'],
      { input: `${notes}\n` },
    );

    if (created.status !== 0) fail(`gh release create ${tag} failed: ${created.stderr.trim()}`);

    console.log(`Released ${tag}.`);
  } else {
    console.log(`${tag} is already released.`);
  }
}
