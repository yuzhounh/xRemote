#!/usr/bin/env bash
# Stop and remove the macOS xRemote ControlHost service. Like the Windows uninstaller, the
# program and private configuration in /usr/local/xremote-control are kept.
# Run: sudo bash uninstall-mac-control-host.sh
set -eu
export PATH=/usr/bin:/bin:/usr/sbin:/sbin
[ "$(id -u)" -eq 0 ] || { echo "run with sudo: sudo bash $0" >&2; exit 1; }
launchctl bootout system/com.xremote.controlhost 2>/dev/null || true
rm -f /Library/LaunchDaemons/com.xremote.controlhost.plist
echo "REMOVED (program and pairing kept in /usr/local/xremote-control)"
