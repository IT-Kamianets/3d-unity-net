// Checks that need no Unity: run in CI and before a pull request (`node .release/check-package.mjs`).
//
//   1. package.json (the Unity package manifest at the repository root) is valid JSON and has the fields UPM needs:
//      a reverse-domain `name` in lower case, a semver `version`, `displayName`, `description`, `unity`.
//   2. Unity imports every file and folder that is not hidden, and needs a `.meta` next to each of them: a visible
//      file without its `.meta` is ignored by Unity (and warned about) in a package installed from git, and a
//      `.meta` without its file is an orphan. Hidden names (starting with a dot) and `node_modules` are skipped,
//      as is everything the repository's .gitignore keeps out (`git ls-files` is the list).
//
// Exit code 1 with one line per problem.
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const rootDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const problems = [];

let manifest;

try {
  manifest = JSON.parse(readFileSync(path.join(rootDir, 'package.json'), 'utf8').replace(/^﻿/, ''));
} catch (error) {
  problems.push(`package.json is not valid JSON: ${error.message}`);
}

if (manifest) {
  if (!/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(manifest.name ?? '')) {
    problems.push(`package.json "name" must be a lower-case reverse-domain name (got ${manifest.name}).`);
  }

  if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(manifest.version ?? '')) {
    problems.push(`package.json "version" must be semver (got ${manifest.version}).`);
  }

  for (const field of ['displayName', 'description', 'unity']) {
    if (typeof manifest[field] !== 'string' || manifest[field] === '') {
      problems.push(`package.json needs a non-empty "${field}".`);
    }
  }

  for (const field of ['devDependencies', 'scripts', 'workspaces']) {
    if (field in manifest) {
      problems.push(`package.json must not have "${field}": the toolchain lives in .release/package.json.`);
    }
  }
}

const listed = spawnSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard'], {
  cwd: rootDir,
  encoding: 'utf8',
  maxBuffer: 64 * 1024 * 1024,
});

if (listed.status !== 0) {
  problems.push(`git ls-files failed: ${listed.stderr.trim()}`);
} else {
  const files = new Set(listed.stdout.split('\0').filter(Boolean));
  const hidden = file => file.split('/').some(part => part.startsWith('.') && !part.endsWith('.meta'));
  const visible = [...files].filter(file => !hidden(file));
  const assets = new Set();

  for (const file of visible) {
    if (file.endsWith('.meta')) continue;

    // The file and every folder above it are assets.
    const parts = file.split('/');

    for (let i = 1; i <= parts.length; i++) assets.add(parts.slice(0, i).join('/'));
  }

  for (const asset of [...assets].sort()) {
    if (!files.has(`${asset}.meta`)) problems.push(`${asset} has no ${asset}.meta (Unity ignores it).`);
  }

  for (const file of visible) {
    if (file.endsWith('.meta') && !assets.has(file.slice(0, -'.meta'.length))) {
      problems.push(`${file} belongs to no file or folder (orphan .meta).`);
    }
  }

  // Two files with one guid break references: Unity regenerates one of them.
  const guids = new Map();

  for (const file of visible.filter(file => file.endsWith('.meta'))) {
    const match = /^guid:\s*([0-9a-f]{32})\s*$/m.exec(readFileSync(path.join(rootDir, file), 'utf8'));

    if (!match) {
      problems.push(`${file} has no valid "guid:" line.`);
    } else if (guids.has(match[1])) {
      problems.push(`${file} and ${guids.get(match[1])} share the guid ${match[1]}.`);
    } else {
      guids.set(match[1], file);
    }
  }
}

if (problems.length > 0) {
  for (const problem of problems) console.error(`::error::${problem}`);

  process.exit(1);
}

console.log('package.json and .meta files are consistent.');
