#!/usr/bin/env bash
set -euo pipefail

# Prints source metrics for the whole solution:
# lines of code per project and the maintainability rules CA1501/CA1502/CA1505/CA1506.

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repository_root=$(cd -- "$script_dir/.." && pwd)
solution_file="$repository_root/CrushConquerAndExterminate.slnx"
rule_set_file="$script_dir/metrics.ruleset"

require_command() {
    if ! command -v "$1" >/dev/null 2>&1; then
        printf 'Required command not found: %s\n' "$1" >&2
        exit 1
    fi
}

require_command dotnet

printf '\n=== Lines of code ===\n\n'
if command -v roslynator >/dev/null 2>&1; then
    roslynator loc "$solution_file" | sed -n '/Lines of code by project/,/total lines/p'
else
    printf 'roslynator not found, skipping line counts.\n'
    printf 'Install it with: dotnet tool install --global roslynator.dotnet.cli\n'
fi

printf '\n=== Maintainability metrics ===\n\n'
build_log=$(mktemp)
trap 'rm -f "$build_log"' EXIT

DOTNET_CLI_UI_LANGUAGE=en \
    dotnet build "$solution_file" --nologo -t:Rebuild -v quiet \
    -p:CodeAnalysisRuleSet="$rule_set_file" >"$build_log" 2>&1 || {
        cat "$build_log" >&2
        exit 1
    }

# Every rule message quotes the symbol name first and the measured value second.
grep -oE "[^ ]+\.cs\([0-9]+,[0-9]+\): warning CA150[0-9]: .*" "$build_log" |
    sed -E "s#^.*/([^/]+\.cs)\(([0-9]+),[0-9]+\): warning (CA[0-9]+): '([^']+)' [^']*'([0-9]+)'.*#\3|\5|\4|\1:\2#" |
    sort -u |
    sort -t'|' -k1,1 -k2,2nr |
    awk -F'|' '
        BEGIN {
            label["CA1501"] = "inheritance depth"
            label["CA1502"] = "cyclomatic complexity"
            label["CA1505"] = "maintainability index"
            label["CA1506"] = "class coupling"
        }
        $1 != rule { rule = $1; printf "%s  %s\n", $1, label[$1] }
        { printf "  %5s  %-32s %s\n", $2, $3, $4 }
        END { if (rule == "") print "  No threshold violations." }
    '

printf '\n'
