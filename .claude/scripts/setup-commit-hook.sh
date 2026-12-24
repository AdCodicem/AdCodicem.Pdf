#!/usr/bin/env bash
# Installs, in a Claude Code web session, the git hook that checks each commit message before the commit is made, with
# the commitlint hook of .pre-commit-config.yaml: the rules CI's "Conventional commits" check applies once the commits
# are pushed, when a wrong line can only be corrected by rewriting them.
#
# Not `pre-commit install`, which a contributor runs: its hooks set the changes not staged aside while they run, and
# bring them back after, under a build or a measurement a session may have running in the same tree. `--all-files` is what
# keeps it from doing so; a hook of this stage is given the message's file alone all the same.
#
# Git runs one hooks directory for every worktree: a branch that does not have the hook in its configuration commits
# unchecked, and so does a session where it cannot be installed, which is told so.
set -uo pipefail

# On a person's machine, `pre-commit install` is theirs to run: nothing is installed there without being asked.
[ "${CLAUDE_CODE_REMOTE:-}" = true ] || exit 0

export PATH="$HOME/.local/bin:$PATH"
cd "$(git rev-parse --show-toplevel)" || exit 0
hook="$(git rev-parse --git-path hooks)/commit-msg"
mark="# Written by .claude/scripts/setup-commit-hook.sh"
log=/tmp/setup-commit-hook.log
version="$(sed -n 's/^ *PRE_COMMIT_VERSION: *//p' .github/workflows/lint.yml)"

if [ -e "$hook" ] && ! grep -qF "$mark" "$hook"; then
    echo "A commit-msg hook is there already, left as it is: $hook"
    exit 0
fi

if ! command -v pre-commit >/dev/null 2>&1; then
    uv tool install "pre-commit==$version" >"$log" 2>&1 || pip install --user "pre-commit==$version" >>"$log" 2>&1
fi

# Checks a message that is right, which also has pre-commit install commitlint now rather than at the first commit.
message="$(mktemp)"
echo "test: check the hook" >"$message"

if ! pre-commit run commitlint --hook-stage commit-msg --commit-msg-filename "$message" --all-files >>"$log" 2>&1; then
    rm -f "$message"
    echo "Commit messages are not checked before the commit: the hook could not be installed. The end of $log:" >&2
    tail -n 10 "$log" >&2
    exit 0
fi

rm -f "$message"
mkdir -p "$(dirname "$hook")"
cat >"$hook" <<HOOK
#!/usr/bin/env bash
$mark
export PATH="\$HOME/.local/bin:\$PATH"
command -v pre-commit >/dev/null 2>&1 || exit 0
grep -qs 'id: commitlint' .pre-commit-config.yaml || exit 0
exec pre-commit run commitlint --hook-stage commit-msg --commit-msg-filename "\$1" --all-files
HOOK
chmod +x "$hook"
echo "Commit messages are checked before each commit (commitlint)."
