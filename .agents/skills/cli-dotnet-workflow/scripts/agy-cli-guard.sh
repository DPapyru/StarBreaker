#!/bin/sh
set -eu

mode="${SB_CLI_GUARD:-edit}"
case "$mode" in
        off|OFF|0|false|FALSE)
                printf '{"decision":"allow"}\n'
                exit 0
                ;;
esac

if ! command -v python3 >/dev/null 2>&1; then
        printf '{"decision":"allow"}\n'
        exit 0
fi

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd) || {
        printf '{"decision":"allow"}\n'
        exit 0
}
repo_root=$(CDPATH= cd -- "$script_dir/../../../.." && pwd) || {
        printf '{"decision":"allow"}\n'
        exit 0
}

exec python3 -c '
import json
import os
import sys

def emit(payload):
        sys.stdout.write(json.dumps(payload, ensure_ascii=False) + "\n")
        sys.exit(0)

repo_root = os.path.realpath(sys.argv[1])
mode = sys.argv[2].strip().lower()
if mode not in ("edit", "strict"):
        mode = "edit"

try:
        data = json.loads(sys.stdin.read() or "{}")
except Exception:
        emit({"decision": "allow"})

tool_call = data.get("toolCall") if isinstance(data, dict) else None
if not isinstance(tool_call, dict):
        emit({"decision": "allow"})

tool_name = str(tool_call.get("name") or "").strip().lower()
args = tool_call.get("args")
if not isinstance(args, dict):
        emit({"decision": "allow"})

target = None
for key in ("Path", "TargetFile", "AbsolutePath", "path", "target_file", "absolute_path", "file_path"):
        value = args.get(key)
        if isinstance(value, str) and value.strip():
                target = value.strip()
                break

if not target:
        emit({"decision": "allow"})

base_dir = data.get("cwd") if isinstance(data.get("cwd"), str) and data.get("cwd") else repo_root
resolved = os.path.realpath(target if os.path.isabs(target) else os.path.join(base_dir, target))
src_root = os.path.realpath(os.path.join(repo_root, "src"))

try:
        under_src = os.path.commonpath([src_root, resolved]) == src_root
except ValueError:
        under_src = False

if not under_src or not resolved.lower().endswith(".cs"):
        emit({"decision": "allow"})

edit_tools = {
        "edit_file",
        "write_file",
        "replace_file_content",
        "multi_replace_file_content",
        "write_to_file",
}
read_tools = {
        "read_file",
        "view_file",
}

if tool_name in edit_tools:
        emit({
                "decision": "deny",
                "reason": "StarBreaker CLI workflow: edit src/**/*.cs via single-file drafts in .local/agent-edits/ and ./src/tools/SbCli/sb apply (see .agents/skills/cli-dotnet-workflow/SKILL.md; set SB_CLI_GUARD=off to allow built-in edits).",
        })

if mode == "strict" and tool_name in read_tools:
        emit({
                "decision": "deny",
                "reason": "StarBreaker CLI workflow (strict): query/read src/**/*.cs via ./src/tools/SbCli/sb (def/refs/instances/members/batch), rg, sed -n, or cat (set SB_CLI_GUARD=edit or off to allow read_file).",
        })

emit({"decision": "allow"})
' "$repo_root" "$mode"
