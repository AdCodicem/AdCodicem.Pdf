#!/usr/bin/env node
// Prints the release notes of a preview: the Conventional Commits since the previous preview, grouped as the
// stable release's notes are, without a token and without the remote.
//
// Usage: node .github/scripts/preview-notes.mjs <version> [rev]     (rev defaults to HEAD)
//   version  the preview being published, X.Y.Z-preview.N; its tag is preview/<version>
//   rev      the commit it was packed from: HEAD, or for a repair the commit it completes
//
// semantic-release writes the stable notes with `@semantic-release/release-notes-generator`, in release.yml.
// A preview is not a release semantic-release knows of, so this script runs that one step itself, with the
// configuration release.yml gives it, as next-version.mjs runs the commit analyzer:
//
//   - the `@semantic-release/release-notes-generator` entry of .releaserc.json, read at `rev`, its preset and
//     presetConfig included, merged over the top-level options as semantic-release merges them; nothing of it
//     is repeated here, so the sections stay those of the stable notes;
//   - the generator and semver as semantic-release itself loads them, resolved from semantic-release's own
//     directory, so that package-lock.json pins them;
//   - the commits since the previous release, read as semantic-release reads them: `git log <from>..<rev>`,
//     the raw message trimmed. Unlike the analyzer, the generator keeps a `[skip release]` commit.
//
// The previous release is the tag nearest to `rev` among those merged into it, of two kinds, and nothing else:
//
//   - a preview tag, `preview/<X.Y.Z-preview.N>`, other than this version's own, which a rerun finds already
//     there;
//   - a stable tag, matching `tagFormat` (v${version}), a valid version and not a prerelease, as
//     next-version.mjs and semantic-release take it.
//
// Nearest, not highest: after a revert a preview can sort above every later one (docs/releasing.md), and the
// stable release cut after a preview starts a new range. A stable tag wins a tie with a preview tag on the same
// commit. With no preview tag yet, the range starts at the last stable tag, v0.1.0 on this repository.
//
// It refuses a shallow clone, and a history with no stable tag: either would cover a range it cannot see.
//
// Output: the notes, in Markdown, on stdout; the range on stderr.
import { createRequire } from "node:module";
import { execFileSync } from "node:child_process";
import { dirname, join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const PREVIEW_PREFIX = "preview/";
const fail = (message) => {
  console.error(`::error::${message}`);
  process.exit(1);
};

const version = process.argv[2] ?? "";
if (!/^\d+\.\d+\.\d+-preview\.\d+$/.test(version)) fail(`'${version}' is not a preview version, X.Y.Z-preview.N.`);
const root = execFileSync("git", ["rev-parse", "--show-toplevel"], {
  cwd: dirname(fileURLToPath(import.meta.url)),
  encoding: "utf8",
}).trim();
const git = (...args) => execFileSync("git", args, { cwd: root, encoding: "utf8", maxBuffer: 1 << 28 });
if (git("rev-parse", "--is-shallow-repository").trim() !== "false") {
  fail("Shallow clone: the tags and the commits since the previous preview are missing. Check out with fetch-depth: 0.");
}
const revArgument = process.argv[3] ?? "HEAD";
let rev;
try {
  rev = git("rev-parse", "--verify", "--quiet", `${revArgument}^{commit}`).trim();
} catch {
  fail(`'${revArgument}' is not a commit of this clone.`);
}

// As next-version.mjs: the files release.yml runs, wherever npm hoisted them.
const fromRoot = createRequire(join(root, "package.json"));
const semanticReleaseDir = dirname(fromRoot.resolve("semantic-release/package.json"));
const fromSemanticRelease = createRequire(join(semanticReleaseDir, "lib", "plugins", "utils.js"));
const load = async (id) => import(pathToFileURL(fromSemanticRelease.resolve(id)).href);
const { default: semver } = await load("semver");
const { generateNotes } = await load("@semantic-release/release-notes-generator");

// Only the shape release.yml uses is supported; anything else fails rather than guesses.
const config = JSON.parse(git("show", `${rev}:.releaserc.json`));
for (const unsupported of ["extends", "generateNotes"]) {
  if (unsupported in config) fail(`.releaserc.json: "${unsupported}" is not supported by preview-notes.mjs.`);
}
const tagFormat = config.tagFormat ?? "v${version}";
const entry = (config.plugins ?? []).find(
  (plugin) => (Array.isArray(plugin) ? plugin[0] : plugin) === "@semantic-release/release-notes-generator"
);
if (!entry) fail(".releaserc.json lists no @semantic-release/release-notes-generator.");
const STEPS = ["verifyConditions", "analyzeCommits", "verifyRelease", "generateNotes", "prepare", "publish", "addChannel", "success", "fail"];
const globalOptions = Object.fromEntries(
  Object.entries(config).filter(([key]) => key !== "plugins" && !STEPS.includes(key))
);
// lib/plugins/normalize.js: the plugin receives { ...options, ...pluginConfig }.
const pluginConfig = { ...globalOptions, ...(Array.isArray(entry) ? entry[1] ?? {} : {}) };

// lib/get-config.js takes the repository URL from the configuration, then from the remote; the generator
// builds the compare, commit and issue links from it.
let repositoryUrl = config.repositoryUrl;
if (!repositoryUrl) {
  try {
    repositoryUrl = git("config", "--get", "remote.origin.url").trim();
  } catch {
    fail("No repositoryUrl in .releaserc.json and no remote named origin: the links would have nowhere to point.");
  }
}

// Every tag merged into rev, sorted into the two kinds above; any other tag is not a release of this project.
// The stable pattern is semantic-release's (lib/branches/get-tags.js): tagFormat with ${version} turned into
// (.+), anchored at the start only. A preview tag never matches it: it does not start with "v", and its version
// is a prerelease besides.
const escape = (text) => text.replace(/[\\^$.*+?()[\]{}|]/g, "\\$&");
const stablePattern = new RegExp(`^${escape(tagFormat.replace("${version}", " ")).replace(" ", "(.+)")}`);
const candidates = git("tag", "--merged", rev)
  .split("\n")
  .map((tag) => tag.trim())
  .filter(Boolean)
  .map((tag) => {
    if (tag.startsWith(PREVIEW_PREFIX)) {
      const previewVersion = tag.slice(PREVIEW_PREFIX.length);
      const valid = /^\d+\.\d+\.\d+-preview\.\d+$/.test(previewVersion) && previewVersion !== version;
      return valid ? { tag, version: previewVersion, stable: false } : null;
    }
    const stableVersion = tag.match(stablePattern)?.[1];
    const valid = stableVersion && semver.valid(semver.clean(stableVersion)) && !semver.prerelease(stableVersion);
    return valid ? { tag, version: stableVersion, stable: true } : null;
  })
  .filter(Boolean);
if (!candidates.some(({ stable }) => stable)) fail(`No stable tag matching ${tagFormat} is merged into ${rev}.`);
const previous = candidates
  .map((candidate) => ({ ...candidate, distance: Number(git("rev-list", "--count", `${candidate.tag}..${rev}`).trim()) }))
  .sort((a, b) => a.distance - b.distance || Number(b.stable) - Number(a.stable) || semver.rcompare(a.version, b.version))[0];
const previousHead = git("rev-list", "-1", previous.tag).trim();

// lib/git.js getCommits: `git log <from>..<to>`, the raw body (%B) trimmed. -z separates the records with NUL,
// which a commit message cannot contain.
const commits = git("log", "-z", "--format=%H%n%B", `${previous.tag}..${rev}`)
  .split("\0")
  .filter(Boolean)
  .map((record) => {
    const newline = record.indexOf("\n");
    return { hash: record.slice(0, newline), message: record.slice(newline + 1).trim() };
  });

const silent = { log() {}, error() {}, warn() {}, success() {} };
const notes = await generateNotes(pluginConfig, {
  commits,
  lastRelease: { gitTag: previous.tag, gitHead: previousHead, version: previous.version },
  nextRelease: { gitTag: `${PREVIEW_PREFIX}${version}`, gitHead: rev, version },
  options: { ...globalOptions, repositoryUrl },
  cwd: root,
  env: process.env,
  logger: silent,
});

// GitHub refuses a release body over 125,000 characters, and the first preview tagged covers every commit since
// v0.1.0, close to 200,000. Past MAX_LENGTH the notes are cut at the end of a line, and say where the rest is;
// the margin is for the packages section preview.yml appends.
const MAX_LENGTH = 120_000;
let body = notes.endsWith("\n") ? notes : `${notes}\n`;
if (body.length > MAX_LENGTH) {
  const compare = body.match(/^## \[[^\]]*\]\(([^)]+)\)/)?.[1];
  const where = compare ? `[the comparison](${compare})` : `the commits from ${previous.tag} to ${rev.slice(0, 7)}`;
  const tail = `\n---\n\nThe notes stop here: a GitHub Release holds at most 125,000 characters. Every commit since ${previous.tag} is in ${where}.\n`;
  body = body.slice(0, body.lastIndexOf("\n", MAX_LENGTH - tail.length) + 1) + tail;
  console.error(`The notes were cut to ${body.length} characters.`);
}

console.error(`${version}: ${commits.length} commits since ${previous.tag} (${previousHead.slice(0, 7)}..${rev.slice(0, 7)}).`);
process.stdout.write(body);
