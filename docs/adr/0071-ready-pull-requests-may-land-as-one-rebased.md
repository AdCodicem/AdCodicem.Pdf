# 71. Ready pull requests may land as one, rebased, a commit each

Date: 2026-12-24

## Status

Accepted on 2026-12-24 by the maintainer. Widens the merge methods the `main` ruleset allows, which CLAUDE.md lets no
change weaken without a decision recorded here.

## Context

Only squash merging was allowed, by the repository's settings and by the `main` ruleset, and `main-human-gates` asks that a
pull request be up to date with `main`. So pull requests that are ready together land one after another, each tested again
on what the one before left: 16 to 35 minutes of CI a merge, more where runners are short. A milestone worked on in parallel
ends in a queue: on 2026-12-24, M07 had five pull requests ready at once, as many to come, and their runs competed for the
same runners, though most of them were thrown away by the next merge.

GitHub's answer is a merge queue, which it offers to the repositories of organizations; this one belongs to a personal
account.

The commit that lands decides the version and the release notes ([ADR 48](0048-one-version-for-every-package-independent-of-dotnet.md)).
With a squash it is the pull request's title, which the `pr-title` check lints. The commits inside a branch were linted by
a check no ruleset required, since none of them landed.

## Decision

We will allow rebase merging beside squash merging, for one use: a pull request that groups others.

1. **A pull request of its own is still squash-merged**, its title and body the commit.
2. **A group is one pull request that carries several, a commit each**: the title of the original with its number, and its
   body. Its branch starts from `main` and holds no merge commit. A conflict is resolved in the commit that meets it.
3. **Only what is ready goes in**: the review rounds ([ADR 54](0054-review-and-documentation-effort-follow-what-protects-the-library.md))
   and the mutation step ([ADR 53](0053-mutation-testing-runs-a-fixed-catalog-over-the-changed-code.md)) of each are over
   first. What CI finds is fixed in the commit that has it, and one that cannot be is taken out.
4. **The group closes the issues**, `Closes #n` in its body; the originals are closed with a link to it once it is merged.
5. **Every commit message is checked before a merge.** The `pre-commit` check, which both rulesets require, runs commitlint
   over each commit of a pull request, and `commits.yml`, which did so without being required, goes.

Nothing else changes: the required checks, the branch up to date with `main`, the linear history, the sign-off of every
commit, no merge commit and no force push.

## Rejected alternatives

- **A merge queue**: not offered to a personal account's repository. If the project moves to an organization, it replaces
  this decision.
- **One squash commit for a group**: no setting to change, but one line of the release notes for several features, and none
  of them can be reverted alone.
- **Dropping the rule that a branch is up to date**: two pull requests, each green alone, could break `main` together.
- **Allowing it for one milestone only**: every milestone worked on in parallel meets the same queue.

## Consequences

- Pull requests that are ready together cost one run instead of one each.
- `main` keeps a commit for each change, its message as before, so that release notes, blame and reverts are unaffected.
- A group is tested whole: a commit in the middle may not build, or pass, by itself, which a bisection can meet.
- One failure holds the whole group back, until it is fixed or taken out.
- A commit that lands so keeps its own author, where a squash gives the pull request's, and GitHub writes it anew without a
  signature, where it signs a squash. No rule here asks for signed commits; `main` accepts none but through a pull request.
- GitHub shows the originals as closed, not merged: the link each is closed with, and the number in the commit's subject,
  say where it went.
- A pull request whose commits are malformed can no longer be merged by squash either, though they would not land: its
  author rewords them. The commit hook refuses them before that.
