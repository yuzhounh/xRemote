#!/usr/bin/env bash
# Install the read-only xRemote ControlHost on macOS. Run from your own account:
#   sudo bash install-mac-control-host.sh <this Mac's EasyTier IPv4 address>
# The service runs as that account, listens only on the given EasyTier address (TCP 24443)
# and answers only its /24 subnet. An existing installation or pairing is never overwritten.
# No pipefail: "cmd | grep -q" would report a false failure when grep exits early.
set -eu
export PATH=/usr/bin:/bin:/usr/sbin:/sbin

ADDRESS="${1:-}"
PORT=24443
LABEL="com.xremote.controlhost"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="/usr/local/xremote-control"
PLIST="/Library/LaunchDaemons/$LABEL.plist"

fail() { echo; echo "FAILED: $*" >&2; exit 1; }

# ---- Preflight: no system changes before this block passes ----
[ "$(uname -s)" = Darwin ] || fail "this script is for macOS"
[ "$(id -u)" -eq 0 ] || fail "run with sudo: sudo bash $0 <this Mac's EasyTier IPv4 address>"
TARGET_USER="${SUDO_USER:-}"
[ -n "$TARGET_USER" ] && [ "$TARGET_USER" != root ] || fail "run from your own account with sudo, not from a root shell"
TARGET_GROUP="$(id -gn "$TARGET_USER")"
ifconfig | awk -v address="$ADDRESS" '$1 == "inet" && $2 == address { found = 1 } END { exit !found }' \
  || fail "specify this Mac's EasyTier IPv4 address; is EasyTier running?"
[ ! -e "$PLIST" ] || fail "already installed; run uninstall-mac-control-host.sh first"
[ ! -e "$ROOT" ] || fail "$ROOT already exists; the existing pairing is not overwritten"
[ -f "$HERE/control_host.py" ] || fail "control_host.py is missing next to this script"
as_user() { sudo -u "$TARGET_USER" "$@"; }
PYTHON="$(as_user /usr/bin/python3 -c 'import sys; print(sys.executable)' 2>/dev/null)" \
  || fail "Python 3 is not available; install the Command Line Tools with: xcode-select --install"
as_user "$PYTHON" -c 'import sys; assert sys.version_info >= (3, 7)' 2>/dev/null || fail "Python 3.7 or newer is required"
# The framework launcher re-executes Python.app, which is the process that accepts connections.
PYTHON_APP="$(as_user "$PYTHON" -c 'import os, sys; print(os.path.join(sys.base_prefix, "Resources/Python.app/Contents/MacOS/Python"))')"
! nc -z -G 2 "$ADDRESS" "$PORT" >/dev/null 2>&1 || fail "port $PORT on $ADDRESS is already in use"
echo "user=$TARGET_USER address=$ADDRESS python=$PYTHON"

# ---- Program (root-owned) and private configuration (account-only) ----
mkdir -p "$ROOT/code"
install -m 644 "$HERE/control_host.py" "$ROOT/code/control_host.py"
chown -R root:wheel "$ROOT"
chmod 755 "$ROOT" "$ROOT/code"
install -d -m 700 -o "$TARGET_USER" -g "$TARGET_GROUP" "$ROOT/data" "$ROOT/logs"
as_user "$PYTHON" "$ROOT/code/control_host.py" --init "$ADDRESS" "$ROOT/data" "$PORT"

cat > "$PLIST" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key>
  <array>
    <string>$PYTHON</string>
    <string>$ROOT/code/control_host.py</string>
    <string>--config</string>
    <string>$ROOT/data/server.json</string>
  </array>
  <key>UserName</key><string>$TARGET_USER</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><true/>
  <key>ThrottleInterval</key><integer>10</integer>
  <key>StandardOutPath</key><string>/dev/null</string>
  <key>StandardErrorPath</key><string>$ROOT/logs/controlhost.err.log</string>
</dict>
</plist>
EOF
chown root:wheel "$PLIST"
chmod 644 "$PLIST"

FW=/usr/libexec/ApplicationFirewall/socketfilterfw
if [ -x "$FW" ] && "$FW" --getglobalstate | grep -qi enabled; then
  for app in "$PYTHON" "$PYTHON_APP"; do
    [ -x "$app" ] || continue
    "$FW" --add "$app"
    "$FW" --unblockapp "$app"
  done
fi
launchctl bootstrap system "$PLIST"

for _ in $(seq 1 30); do
  nc -z -G 2 "$ADDRESS" "$PORT" >/dev/null 2>&1 && break
  sleep 1
done
nc -z -G 2 "$ADDRESS" "$PORT" >/dev/null 2>&1 || fail "the service did not start; see $ROOT/logs/controlhost.err.log"
echo
echo "Pairing file (contains the management key; import it only into your own client):"
echo "  $ROOT/data/pairing.json"
echo "READY"
