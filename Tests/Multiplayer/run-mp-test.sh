#!/usr/bin/env bash
# End-to-end multiplayer sync test for Requisition.
#
# Builds a temporary test copy of the mod with MPTestDriver.cs compiled in, starts a
# dedicated tModLoader server, connects two real tModLoader clients over loopback, and
# checks that both clients observe every storage operation correctly.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TML_DIR="${TML_DIR:-/mnt/FourthStorageSSD/SteamLibrary/steamapps/common/tModLoader}"
TML_SAVE_DIR="${TML_SAVE_DIR:-$HOME/.local/share/Terraria/tModLoader}"
DOTNET="${DOTNET:-dotnet}"
GAMESCOPE="${GAMESCOPE:-gamescope}"
CLIENT_START_TIMEOUT="${CLIENT_START_TIMEOUT:-40}"
WORKDIR="${MPTEST_DIR:-$(mktemp -d "${TMPDIR:-/tmp}/ts-mp-test.XXXXXX")}"

if [[ ! -f "$TML_DIR/tModLoader.dll" ]]; then
    echo "error: tModLoader.dll not found under TML_DIR=$TML_DIR" >&2
    exit 1
fi
if ! command -v "$GAMESCOPE" >/dev/null 2>&1; then
    echo "error: $GAMESCOPE not found (needed for headless clients); install gamescope or set GAMESCOPE" >&2
    exit 1
fi

mkdir -p "$WORKDIR"
export MPTEST_DIR="$WORKDIR"
rm -rf "$WORKDIR/src" "$WORKDIR/buildsave" "$WORKDIR/srv" "$WORKDIR/c1" "$WORKDIR/c2"
rm -f "$WORKDIR"/setup.txt "$WORKDIR"/phase.txt "$WORKDIR"/ready_*.txt \
      "$WORKDIR"/result_*.txt "$WORKDIR"/done_*.txt "$WORKDIR"/driver_*.log

PIDS=()
kill_group() {
    local pid="$1"
    [[ -n "$pid" ]] || return 0
    kill -- -"$pid" 2>/dev/null || kill "$pid" 2>/dev/null || true
}
cleanup() {
    local pid pf
    for pf in "$WORKDIR"/*.pid; do
        [[ -f "$pf" ]] || continue
        pid="$(cat "$pf" 2>/dev/null || true)"
        kill_group "$pid"
    done
    for pid in "${PIDS[@]:-}"; do
        kill_group "$pid"
    done
    sleep 0.5
    for pf in "$WORKDIR"/*.pid; do
        [[ -f "$pf" ]] || continue
        pid="$(cat "$pf" 2>/dev/null || true)"
        [[ -n "$pid" ]] || continue
        kill -9 -- -"$pid" 2>/dev/null || kill -9 "$pid" 2>/dev/null || true
    done
    for pid in "${PIDS[@]:-}"; do
        [[ -n "$pid" ]] || continue
        kill -9 -- -"$pid" 2>/dev/null || kill -9 "$pid" 2>/dev/null || true
    done
}
trap cleanup EXIT

echo "== workdir: $WORKDIR"

# ── 1. Build an isolated test copy of the mod ──────────────────────────────
mkdir -p "$WORKDIR/src/TerraStorage" "$WORKDIR/buildsave/Mods"
(
    cd "$REPO_ROOT"
    git ls-files -z --cached --others --exclude-standard \
        | tar --null -T - -cf - | tar -xf - -C "$WORKDIR/src/TerraStorage"
)
cat > "$WORKDIR/src/tModLoader.targets" <<EOF
<Project ToolsVersion="14.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <Import Project="$TML_DIR/tMLMod.targets" />
</Project>
EOF
cp "$REPO_ROOT/Tests/Multiplayer/MPTestDriver.cs" "$WORKDIR/src/TerraStorage/Systems/MPTestDriver.cs"

python3 - "$WORKDIR/src/TerraStorage/Requisition.csproj" <<'PY'
import sys
p = sys.argv[1]
s = open(p).read()
s = s.replace(
    "<AssemblyName>TerraStorage</AssemblyName>",
    "<BuildMod>false</BuildMod>\n    <TargetFramework>net8.0</TargetFramework>\n    <AssemblyName>TerraStorage</AssemblyName>",
)
s = s.replace(
    '<Compile Remove="Tests\\**" />',
    '<Compile Remove="Tests\\**" />\n    <Compile Remove="Systems\\AndroLibCompat.cs" />',
)
open(p, "w").write(s)
PY

echo "== building test assembly"
if ! "$DOTNET" build "$WORKDIR/src/TerraStorage/Requisition.csproj" -v:q > "$WORKDIR/build.log" 2>&1; then
    tail -60 "$WORKDIR/build.log" >&2
    exit 1
fi

echo "== packaging test .tmod"
DEFINES='TRACE;JETBRAINS_ANNOTATIONS;TML_2026_10;DEBUG;NET;NET8_0;NETCOREAPP;NET5_0_OR_GREATER;NET6_0_OR_GREATER;NET7_0_OR_GREATER;NET8_0_OR_GREATER;NETCOREAPP1_0_OR_GREATER;NETCOREAPP1_1_OR_GREATER;NETCOREAPP2_0_OR_GREATER;NETCOREAPP2_1_OR_GREATER;NETCOREAPP2_2_OR_GREATER;NETCOREAPP3_0_OR_GREATER;NETCOREAPP3_1_OR_GREATER'
if ! (
    cd "$TML_DIR"
    "$DOTNET" tModLoader.dll -server -build "$WORKDIR/src/TerraStorage/" \
        -eac "$WORKDIR/src/TerraStorage/bin/Debug/net8.0/TerraStorage.dll" \
        -define "$DEFINES" -unsafe false -tmlsavedirectory "$WORKDIR/buildsave"
) > "$WORKDIR/package.log" 2>&1; then
    tail -60 "$WORKDIR/package.log" >&2
    exit 1
fi
TEST_TMOD="$WORKDIR/buildsave/Mods/TerraStorage.tmod"
if [[ ! -f "$TEST_TMOD" ]]; then
    echo "error: test .tmod was not produced" >&2
    tail -60 "$WORKDIR/package.log" >&2
    exit 1
fi

# ── 2. Prepare isolated server/client save dirs ────────────────────────────
for d in srv c1 c2; do
    mkdir -p "$WORKDIR/$d/Mods" "$WORKDIR/$d/Worlds" "$WORKDIR/$d/Players"
    ln -sfn "$TEST_TMOD" "$WORKDIR/$d/Mods/TerraStorage.tmod"
    printf '["TerraStorage"]' > "$WORKDIR/$d/Mods/enabled.json"
done

PLAYER_A="${MPTEST_PLAYER_A:-}"
PLAYER_B="${MPTEST_PLAYER_B:-}"
if [[ -z "$PLAYER_A" || -z "$PLAYER_B" ]]; then
    mapfile -t FOUND_PLAYERS < <(find "$TML_SAVE_DIR/Players" -maxdepth 1 -name '*.plr' | sort | head -n 2)
    if [[ ${#FOUND_PLAYERS[@]} -lt 2 ]]; then
        echo "error: need two player .plr files under $TML_SAVE_DIR/Players or set MPTEST_PLAYER_A/B" >&2
        exit 1
    fi
    PLAYER_A="${PLAYER_A:-${FOUND_PLAYERS[0]}}"
    PLAYER_B="${PLAYER_B:-${FOUND_PLAYERS[1]}}"
fi
cp "$PLAYER_A" "$WORKDIR/c1/Players/Alice.plr"
cp "$PLAYER_B" "$WORKDIR/c2/Players/Bob.plr"

WORLD_WLD="$WORKDIR/srv/Worlds/MPTest.wld"
if [[ -n "${MPTEST_WORLD:-}" ]]; then
    SRC_WLD="$MPTEST_WORLD"
    SRC_BASE="${SRC_WLD%.wld}"
    cp "$SRC_WLD" "$WORLD_WLD"
    [[ -f "$SRC_BASE.twld" ]] && cp "$SRC_BASE.twld" "$WORKDIR/srv/Worlds/MPTest.twld"
    AUTOCREATE=0
else
    AUTOCREATE=1
fi

cat > "$WORKDIR/srv/serverconfig.txt" <<EOF
world=$WORLD_WLD
worldname=MPTest
worldpath=$WORKDIR/srv/Worlds
autocreate=$AUTOCREATE
port=7777
maxplayers=8
npcstream=60
priority=1
EOF

# ── 3. Start the dedicated server ──────────────────────────────────────────
echo "== starting server"
pushd "$TML_DIR" >/dev/null
setsid nohup "$DOTNET" tModLoader.dll -server -nosteam \
    -config "$WORKDIR/srv/serverconfig.txt" \
    -tmlsavedirectory "$WORKDIR/srv" \
    > "$WORKDIR/srv/server.out" 2>&1 < /dev/null &
SERVER_PID=$!
popd >/dev/null
echo "$SERVER_PID" > "$WORKDIR/server.pid"
PIDS+=("$SERVER_PID")

for _ in $(seq 1 240); do
    if [[ -f "$WORKDIR/setup.txt" ]] && grep -q 'Server started' "$WORKDIR/srv/server.out"; then
        break
    fi
    if ! kill -0 "$SERVER_PID" 2>/dev/null; then
        echo "error: server exited before becoming ready" >&2
        tail -80 "$WORKDIR/srv/server.out" >&2
        exit 1
    fi
    sleep 0.5
done
if [[ ! -f "$WORKDIR/setup.txt" ]]; then
    echo "error: server did not create test world setup" >&2
    tail -80 "$WORKDIR/srv/server.out" >&2
    exit 1
fi
echo "== server ready: $(tr '\n' ' ' < "$WORKDIR/setup.txt")"

# ── 4. Connect two clients and wait for both to sync ───────────────────────
start_client() {
    local role="$1" dir="$2" player="$3"
    pushd "$TML_DIR" >/dev/null
    MPTEST_DIR="$WORKDIR" MPTEST_ROLE="$role" \
        setsid timeout "${MPTEST_CLIENT_TIMEOUT:-240}s" \
        "$GAMESCOPE" --backend headless -W 640 -H 480 -- \
        "$DOTNET" tModLoader.dll -nosteam -tmlsavedirectory "$dir" \
        -j 127.0.0.1 -player "$player" \
        > "$dir/client.out" 2>&1 < /dev/null &
    local pid=$!
    popd >/dev/null
    PIDS+=("$pid")
    echo "$pid"
}

launch_ready() {
    local role="$1" dir="$2" player="$3"
    local attempt pid
    for attempt in 1 2 3; do
        rm -f "$WORKDIR/ready_${role}.txt"
        start_client "$role" "$dir" "$player" > "$WORKDIR/${role}.pid"
        pid="$(cat "$WORKDIR/${role}.pid")"
        for _ in $(seq 1 $((CLIENT_START_TIMEOUT * 2))); do
            if [[ -f "$WORKDIR/ready_${role}.txt" ]]; then
                echo "$pid"
                return 0
            fi
            if ! kill -0 "$pid" 2>/dev/null; then
                break
            fi
            sleep 0.5
        done
        echo "warning: $role did not become ready (attempt $attempt), retrying" >&2
        kill -- -"$pid" 2>/dev/null || kill "$pid" 2>/dev/null || true
        sleep 1
    done
    echo "error: $role failed to connect" >&2
    tail -80 "$dir/client.out" >&2 || true
    return 1
}

echo "== launching Alice"
ALICE_PID="$(launch_ready Alice "$WORKDIR/c1" "$WORKDIR/c1/Players/Alice.plr")"
PIDS+=("$ALICE_PID")

echo "== launching Bob"
BOB_PID="$(launch_ready Bob "$WORKDIR/c2" "$WORKDIR/c2/Players/Bob.plr")"
PIDS+=("$BOB_PID")

# ── 5. Wait for both result files ──────────────────────────────────────────
for _ in $(seq 1 200); do
    if [[ -f "$WORKDIR/result_Alice.txt" && -f "$WORKDIR/result_Bob.txt" ]]; then
        break
    fi
    sleep 0.5
done

echo "== results"
for role in Alice Bob; do
    if [[ -f "$WORKDIR/result_${role}.txt" ]]; then
        echo "  $role: $(cat "$WORKDIR/result_${role}.txt")"
    else
        echo "  $role: TIMEOUT (no result file)"
    fi
done

ok=true
for role in Alice Bob; do
    if [[ ! -f "$WORKDIR/result_${role}.txt" ]] || ! grep -q '^RESULT PASS$' "$WORKDIR/result_${role}.txt"; then
        ok=false
    fi
done

if [[ "$ok" != true ]]; then
    echo "== driver logs"
    for f in "$WORKDIR"/driver_*.log; do
        [[ -f "$f" ]] && { echo "--- $f"; cat "$f"; }
    done
    echo "== server tail"
    tail -60 "$WORKDIR/srv/server.out" || true
    echo "== Alice tail"
    tail -40 "$WORKDIR/c1/client.out" || true
    echo "== Bob tail"
    tail -40 "$WORKDIR/c2/client.out" || true
    exit 1
fi

echo "== PASS"
