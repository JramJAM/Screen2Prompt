#!/usr/bin/env bash
# Run a built test executable or an extracted launcher on two private displays.
set -euo pipefail

run_display() (
    backend=$1
    shift
    echo "Testing $1 on native $backend"
    unset DISPLAY XAUTHORITY WAYLAND_DISPLAY WAYLAND_SOCKET DBUS_SESSION_BUS_ADDRESS GDK_BACKEND
    profile=$(mktemp -d /tmp/stbc.XXXXXXXX)
    weston_pid=
    cleanup() {
        if [[ -n $weston_pid ]]; then
            kill "$weston_pid" 2>/dev/null || true
            wait "$weston_pid" || true
        fi
        rm -rf -- "$profile"
    }
    trap cleanup EXIT
    export HOME="$profile" TMPDIR="$profile/tmp" XDG_RUNTIME_DIR="$profile/run"
    export XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
    export XDG_DATA_HOME="$profile/data" XDG_STATE_HOME="$profile/state"
    mkdir -m 700 "$TMPDIR" "$XDG_RUNTIME_DIR"
    export XDG_SESSION_TYPE="$backend" STBC_EXPECT_BACKEND="$backend" NO_AT_BRIDGE=1

    if [[ $backend == x11 ]]; then
        dbus-run-session -- xvfb-run -a timeout 45 "$@"
        return
    fi

    socket=wayland-test
    weston --no-config --backend=headless-backend.so --socket="$socket" --idle-time=0 \
        --width=1600 --height=1000 --log="$profile/weston.log" &
    weston_pid=$!
    for ((attempt=0; attempt<100; attempt++)); do
        kill -0 "$weston_pid" 2>/dev/null || break
        if [[ -S $XDG_RUNTIME_DIR/$socket ]]; then
            export WAYLAND_DISPLAY="$socket"
            dbus-run-session -- timeout 45 "$@"
            return
        fi
        sleep 0.05
    done
    echo "Headless Weston did not start." >&2
    cat "$profile/weston.log" >&2
    exit 1
)

run_display wayland "$@"
run_display x11 "$@"
