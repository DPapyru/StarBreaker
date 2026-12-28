# CLI .NET Workflow Reference

Complete CLI specification, draft protocol, daemon management, AGY customization boundaries, and troubleshooting for [SKILL.md](SKILL.md). Every command, option, and exit code below matches `src/tools/SbCli/`.

## 1. Entrypoint Script (`./src/tools/SbCli/sb`)

- Invokes prebuilt `src/tools/SbCli/bin/Release/net8.0/SbCli.dll` (falling back to `Debug` if present).
- Automatically runs `dotnet build src/tools/SbCli/SbCli.csproj -c Release --nologo -v quiet` when the DLL is missing or any `*.cs` / `*.csproj` under `src/tools/SbCli/` or `src/tools/SbLint/` is newer than the DLL, and stops any running daemon built from an older binary.
- All runtime state (`.local/sbcli/daemon.sock`, `.local/sbcli/daemon.sock.pid`, `.local/sbcli/*.metadata.json`) and edit drafts (`.local/agent-edits/`) live under gitignored `.local/`.

## 2. Command & Option Reference

### Common Options

| Option | Values / Default | Applies To | Description |
| :--- | :--- | :--- | :--- |
| `--scope` | `game\|tests\|all` (default `all`; `apply` auto-infers) | Query, `batch`, `apply` | Restricts Roslyn workspace scope to `StarBreaker`, `StarBreaker.Tests`, or both. |
| `--limit` | Positive int (default `30`) | Query, `apply` | Maximum hits or diagnostics emitted before per-file overflow summary. |
| `--no-daemon` | Flag | Query, `batch`, `apply` | Runs Roslyn in-process instead of connecting to/starting the background daemon. |
| `--repo` | Directory path | All commands | Overrides automatic upward search for `StarBreaker.sln`. |
| `--socket` | File path | Query, `apply`, `daemon` | Overrides default Unix Domain Socket path (`.local/sbcli/daemon.sock`). |
| `--idle-seconds` | Positive int (default `900`) | Query, `apply`, `daemon start` | Daemon idle auto-exit timeout in seconds. |
| `--idle-minutes` | Positive int | Query, `apply`, `daemon start` | Daemon idle auto-exit timeout in minutes (`N * 60` seconds). |
| `--expect-rev` | Non-negative int | Query, `batch` | Emits `[stale]` header if daemon/workspace revision differs from expected value. |

### Query Commands

| Command | Extra Options | Output Format |
| :--- | :--- | :--- |
| `sb query <keyword>` | `--limit N` | Matching test methods plus up to three source-resolved usages per method. Aliases: 实体, 组件, 对象池, 回收, 生成. |
| `sb def <Symbol>` | Common options | `DEF <kind> <signature> @ <relPath>:<line>` |
| `sb refs <Symbol>` | `--kind all\|call\|type\|read\|write` | `REF <kind> [<signature>] @ <relPath>:<line> \| <snippet>` |
| `sb instances <TypeName>` | Common options | `NEW` / `PROD` / `CALL` / `VAR` hits (ordered by bucket) |
| `sb members <TypeName>` | `--kind all\|method\|field\|prop` | `MEM <kind> <signature> @ <relPath>:<line>` |
| `sb show <Symbol> [fileFilter]` | Common options | `SHOW <kind> <sig> @ <relPath>:<start>-<end>` + full source (or `AMBIGUOUS` + `CAND` list on overload/`partial` match) |
| `sb diag [file...]` | `--no-lint`, Common options | `<relPath>:<line> [<Id>] [warning: ]<Message>` (compile + `SbLint`; 0 bytes when clean; errors before warnings) |
| `sb batch` | Common options | Reads lines from stdin (`#` comments and blank lines ignored; quotes supported); emits `=== <line> ===` per command; nested `batch` forbidden (exit `2`) |

For commands other than `query`, output truncation uses `--limit` (default `30`) and caps line snippets at `100` characters. Overflow appends `... +<N> more (limit <L>): <file> (+<count>), ...` (up to 8 files plus remaining file count).

### Batch Example

```sh
./src/tools/SbCli/sb batch --scope game <<'EOF'
def EntitySystem.Spawn
instances Entity --limit 15
members Entity --kind field
EOF
```

### Apply Command

```sh
./src/tools/SbCli/sb apply <draft-file-or-dir...> [--worktree] [--keep-drafts] [--strict-exit] [--no-diag] [--no-lint] [--no-daemon] [--scope game|tests|all] [--limit 30]
```

| Option | Behavior |
| :--- | :--- |
| `--worktree` | Skips the default `git status` clean-target check against `HEAD` (useful when fixing errors on an uncommitted file). |
| `--keep-drafts` | Retains draft files after successful apply instead of deleting them automatically. |
| `--strict-exit` | Returns exit code `1` (instead of default `0`) when post-apply compile or `SbLint` diagnostics find **Error**-level issues (Warnings do not trigger exit `1`). |
| `--no-diag` | Skips post-apply Roslyn and `SbLint` incremental diagnostics. |
| `--no-lint` | Skips `SbLint` rules while still running Roslyn compile diagnostics. |
| `--no-daemon` | Runs post-apply diagnostics in-process rather than via the daemon. |

Notes:
- Passing a directory scans it recursively in ordinal order and skips hidden files/directories starting with `.`.
- Post-apply diagnostics run only when at least one `.cs` file was applied; if `--scope` is omitted, scope auto-infers `game` (all under `src/game/`), `tests` (all under `src/tests/`), or `all`.
- Files are written in UTF-8 without BOM.

### Apply commits and local memory

On branches matching `<type>/<number>-<slug>`, a changed batch is committed before diagnostics. The CLI uses literal target paths and `git commit --only`. An unchanged batch creates no commit. Other branches, detached HEAD and `--worktree` keep manual commit behavior. A failed commit returns 1 and leaves files and drafts on disk. Check `git status` for new paths marked intent-to-add. Never commit to integration branches.

`sb apply` appends failures to `.local/sbcli/failures.db` (SQLite). The local database contains command arguments, HEAD when available, and error output. A diagnostic can be recorded even when the default exit code is 0. No data is pushed or imported from Markdown.

- `sb memory query [keyword] [--file fragment] [--head prefix] [--limit N]` searches message and command text, newest first. The file fragment is literal.
- `sb memory resolve <failure-id> "<summary>"` appends a repair with current HEAD and the full committed diff since the failure. Uncommitted edits are excluded. If no baseline was available the patch is empty.
- `sb memory show <repair-id>` prints the saved patch. Do not put credentials in arguments or summaries.

### Daemon Management

```sh
./src/tools/SbCli/sb daemon start [--idle-seconds N | --idle-minutes N] [--foreground] [--repo <path>] [--socket <path>]
./src/tools/SbCli/sb daemon status [--repo <path>] [--socket <path>]
./src/tools/SbCli/sb daemon stop [--repo <path>] [--socket <path>]
```

- `start` / `status` (when active) print: `running pid=<pid> uptime=<sec>s trees=<count> rev=<rev> socket=<path>`.
- `status` (when inactive) prints `stopped`; `stop` prints `stopped` or `not running`.
- Queries automatically start the daemon on demand unless `--no-daemon` is passed, refresh modified `SyntaxTree`s incrementally by `(LastWriteUtcTicks, Length)`, increment `rev` on workspace changes, and auto-restart if `SbCli.dll`'s build stamp (`ModuleVersionId`) changes.
- In harnesses that reap background children after each non-daemon shell command (such as Antigravity's default `run_command`), start `./src/tools/SbCli/sb daemon start --foreground` as a daemon task (`IsDaemon: true`) to keep one warm daemon alive across separate tool calls, and run `./src/tools/SbCli/sb daemon stop` when finished.
- `[stale]` is prepended to stdout when workspace files change while a query is executing or when `--expect-rev` mismatches the current `rev`.

## 3. Single-File Draft Protocol

Each draft file modifies **exactly one** repository-relative target file. All line numbers are 1-based against the pre-edit file (`git HEAD` by default) and applied bottom-to-top internally (`AppendAfter` -> `ReplaceRange`/`DeleteRange` -> `InsertBefore` when sharing a line number).

| Directive | Block? | Semantics | Constraints |
| :--- | :--- | :--- | :--- |
| `@file <rel-path>` | No | Declares target file | Mandatory first directive; exactly once per draft; relative inside repo; `.git` forbidden |
| `@a <line> [\| <anchor>]` | Yes (`@end`) | Append lines after `<line>` | `<line> >= 0` (`0` inserts at top of file; `@a 0` forbids `\| <anchor>`) |
| `@i <line> [\| <anchor>]` | Yes (`@end`) | Insert lines before `<line>` | `<line> >= 1` |
| `@r <start>[-<end>] [\| <anchor>]` | Yes (`@end`) | Replace inclusive range `<start>..<end>` | `1 <= start <= end`; single `<n>` replaces line `<n>`; anchor checked against `<start>` |
| `@d <start>[-<end>] [\| <anchor>]` | No | Delete inclusive range `<start>..<end>` | Single-line directive (do **not** add `@end`); anchor checked against `<start>` |
| `@r sym <Symbol>` | Yes (`@end`) | Replace entire member/type declaration | Preserves leading blank lines & indentation; disambiguate overloads via `Type.Method(int)` |
| `@d sym <Symbol>` | No | Delete entire member/type declaration | Single-line directive (no `@end`); removes at most one trailing blank separator line |
| `@a sym <Symbol>` / `@i sym <Symbol>` | Yes (`@end`) | Insert after/before member, or append to end / insert at start of `<Type>` body | Auto-indents unindented blocks to target/member indent |
| `@r/@a/@i match [in <Symbol>]` | Yes (`@with` + `@end`) | Replace / insert after / insert before snippet | Indentation-normalized strict single match (0 hits prints scope preview; >1 hits prints all hit ranges) |
| `@w` | Yes (`@end`) | Create or overwrite entire file | No arguments; cannot mix with other directives in the same draft |

### Validation Guarantees (All-or-Nothing Before Disk Write)

1. Rejects missing `@file`, multiple `@file`, unclosed blocks, missing/duplicate `@with`, unknown directives, or empty drafts.
2. Rejects duplicate target paths across the same `sb apply` invocation.
3. Rejects dirty targets relative to `git HEAD` unless `--worktree` is set.
4. Rejects out-of-bounds lines, missing/ambiguous `sym` (listing candidate signatures + ranges), 0/multi-hit `match`, overlapping mixed edits, and `| <anchor>` mismatches.
5. On any failure above, exits `2`, modifies zero target files, and leaves drafts untouched.

### Draft Example

```sh
mkdir -p .local/agent-edits
cat <<'EOF' > .local/agent-edits/01-EntitySystem.edit
@file src/game/Entities/EntitySystem.cs
@a 15 | public const int DefaultCapacity
        public const int MaxBatch = 64;
@end
@d 42-43 | LegacyUnusedHelper
EOF
./src/tools/SbCli/sb apply .local/agent-edits
```

## 4. Exit Codes

| Code | Meaning |
| :--- | :--- |
| `0` | Success (`def`/`refs`/`instances`/`members`/`show`/`batch`/`daemon`; `diag` with 0 error-level diagnostics; `apply` written, even with errors unless `--strict-exit`). |
| `1` | `diag` or `apply --strict-exit` reported compile or `SbLint` error(s) (warnings alone exit `0`); `daemon start` failed; runtime I/O or missing `StarBreaker.sln` error. |
| `2` | Invalid arguments/options, unknown command/subcommand, nested `batch`, or `apply` pre-write validation failure (syntax, dirty target, anchor/sym/match failure, overlap, bounds, duplicate target). |

## 5. Antigravity (AGY) Customization Verification & Guard Hook

Verified against AGY's official customization system (`agy-customizations`):

- **Supported official mechanisms**:
  - Workspace rules (`AGENTS.md` / `GEMINI.md`, always-on hierarchical discovery up to repo root; 24 KB/file cap, 20,000-token aggregate budget).
  - Workspace skills (`.agents/skills/<name>/SKILL.md`, progressive disclosure of `name` + `description`).
  - Lifecycle hooks (`.agents/hooks.json`, `PreToolUse` / `PostToolUse` / `SessionStart` / `PreInvocation` / `PostInvocation` / `Stop`, camelCase protojson stdin/stdout contract).
- **Official capability boundary**: AGY's customization schemas do **not** provide a config switch to physically remove or hide built-in tool schemas (`read_file`, `edit_file`, `write_file`) from the model.
- **Sanctioned convergence path in StarBreaker**:
  1. Rules + Skill guidance (`AGENTS.md` + `.agents/skills/cli-dotnet-workflow/SKILL.md`).
  2. Workspace `PreToolUse` hook in `.agents/hooks.json` running `sh ./skills/cli-dotnet-workflow/scripts/agy-cli-guard.sh`, controlled by `SB_CLI_GUARD`:

| `SB_CLI_GUARD` | `src/**/*.cs` Edit/Write Tools | `src/**/*.cs` Read Tools | Docs / Images / Configs / `.local/` / External |
| :--- | :--- | :--- | :--- |
| `edit` (default) | `deny` -> redirects to `.local/agent-edits/` + `sb apply` | `allow` | `allow` |
| `strict` | `deny` -> redirects to `.local/agent-edits/` + `sb apply` | `deny` -> redirects to `sb` / `rg` / `sed -n` / `cat` | `allow` |
| `off` (`0`/`false`) | `allow` | `allow` | `allow` |

Set `"enabled": false` in `.agents/hooks.json` or `SB_CLI_GUARD=off` to disable immediately.

## 6. Troubleshooting

- **`ERR dirty <file>: commit first or pass --worktree`**: Target file differs from `git HEAD`. Micro-commit on your feature branch first so line numbers match `HEAD`, or explicitly pass `--worktree` when iterating on uncommitted edits.
- **`ERR anchor mismatch`**: Check the ±2 printed context lines, adjust the draft line number or anchor substring, and re-run `sb apply`.
- **`[stale]` prefix on query output**: Another edit occurred during the query or `--expect-rev` was outdated; re-run the query before preparing edits.
- **Metadata or daemon out of sync after `csproj` / restore changes**: Daemon automatically checks `csproj` and `obj/project.assets.json` timestamps; if needed, run `dotnet restore StarBreaker.sln` and `./src/tools/SbCli/sb daemon stop` (next query restarts cleanly).
- **Clean shutdown after session**: Run `./src/tools/SbCli/sb daemon stop` and verify `./src/tools/SbCli/sb daemon status` prints `stopped`.

## 7. Compound Shell Examples

### Read / Query Batch (single shell call, `;` + `|| true`)

```sh
printf '=== sb batch ===\n'
./src/tools/SbCli/sb batch --scope game <<'EOF'
def SystemFontRenderer
members SystemFontRenderer
EOF
printf '=== targeted lines ===\n'
sed -n '1,60p' src/game/Rendering/SystemFontRenderer.cs
printf '=== literal search ===\n'
rg -n 'SystemFontRenderer' src/game/ src/tests/ || true
```

### Multi-Draft + Apply Batch (single shell call, `set -e` fail-fast)

```sh
set -e
mkdir -p .local/agent-edits
cat <<'EOF' > .local/agent-edits/01-TargetA.edit
@file src/game/Entities/TargetA.cs
@a 15 | public int Id
        public int Extra;
@end
EOF
cat <<'EOF' > .local/agent-edits/02-TargetB.edit
@file src/tests/Unit/TargetATests.cs
@w
using Xunit;
namespace StarBreaker.Tests.Unit;
public sealed class TargetATests { }
@end
EOF
./src/tools/SbCli/sb apply .local/agent-edits
```
