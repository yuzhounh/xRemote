#!/bin/bash
# Update the existing Mac LaunchDaemon in place. Run from the staged package with sudo.
set -eu
export PATH=/usr/bin:/bin:/usr/sbin:/sbin

root=/usr/local/xremote-control
code="$root/code"
program="$code/control_host.py"
data="$root/data"
label=com.xremote.controlhost
service="system/$label"
plist="/Library/LaunchDaemons/$label.plist"
here="$(cd "$(dirname "$0")" && pwd -P)"
candidate="$here/control_host.py"

fail() { printf '%s\n' "$*" >&2; exit 1; }
[ "$(uname -s)" = Darwin ] || fail "Run on the Mac containing the installed ControlHost."
[ "$(id -u)" -eq 0 ] || fail "Administrator approval is required."
for path in "$root" "$code" "$program" "$plist"; do
    [ -e "$path" ] && [ ! -L "$path" ] && [ "$(stat -f '%u' "$path")" -eq 0 ] || fail "Unexpected installation path: $path"
done
[ -f "$candidate" ] && [ "$candidate" != "$program" ] || fail "The staged ControlHost program is missing."
python="$(/usr/libexec/PlistBuddy -c 'Print :ProgramArguments:0' "$plist")"
[ -x "$python" ] || fail "The existing Python executable is unavailable."
[ "$(/usr/libexec/PlistBuddy -c 'Print :ProgramArguments:1' "$plist")" = "$program" ] || fail "Unexpected LaunchDaemon program."
[ "$(/usr/libexec/PlistBuddy -c 'Print :ProgramArguments:2' "$plist")" = "--config" ] || fail "Unexpected LaunchDaemon arguments."
[ "$(/usr/libexec/PlistBuddy -c 'Print :ProgramArguments:3' "$plist")" = "$data/server.json" ] || fail "Unexpected LaunchDaemon configuration."
[ -r "$data/pairing.json" ] || fail "Existing ControlHost pairing is unavailable."
/bin/launchctl print "$service" >/dev/null || fail "Existing ControlHost service is not loaded."

version="$(sed -n 's/^VERSION = "\([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\)"$/\1/p' "$candidate")"
[ -n "$version" ] || fail "Invalid staged ControlHost version."

lock="$code/.update-lock"
mkdir -m 700 "$lock" || fail "Another ControlHost update holds the update lock."
staged=
backup=
swapped=0
finish() {
    status=$?
    trap - EXIT HUP INT TERM
    if [ "$status" -ne 0 ] && [ "$swapped" -eq 1 ]; then
        printf 'Restoring the previous ControlHost from %s\n' "$backup" >&2
        if install -o root -g wheel -m 644 "$backup/control_host.py" "$lock/restore.py" &&
           mv -f "$lock/restore.py" "$program" &&
           /bin/launchctl kickstart -k "$service"; then
            printf '%s\n' "Previous ControlHost restored." >&2
        else
            printf 'Automatic rollback needs attention. Backup: %s\n' "$backup" >&2
        fi
    fi
    [ -z "$staged" ] || rm -f "$staged"
    rmdir "$lock" 2>/dev/null || true
    exit "$status"
}
trap finish EXIT
trap 'exit 130' HUP INT TERM
staged="$(mktemp "$code/.control-host-new.XXXXXXXX")"
install -o root -g wheel -m 644 "$candidate" "$staged"
[ "$("$python" -B "$staged" --version)" = "$version" ] || fail "The staged program does not report the package version."
backup_root="$root/rollback"
[ ! -L "$backup_root" ] || fail "Unexpected rollback directory."
install -d -o root -g wheel -m 755 "$backup_root"
backup="$(mktemp -d "$backup_root/$version.XXXXXXXX")"
install -o root -g wheel -m 644 "$program" "$backup/control_host.py"

swapped=1
mv -f "$staged" "$program"
/bin/launchctl kickstart -k "$service"
"$python" -B - "$version" "$data/pairing.json" <<'PY'
import hashlib
import hmac
import http.client
import json
import ssl
import sys
import time

version, pairing_path = sys.argv[1:]
with open(pairing_path) as source:
    pairing = json.load(source)
context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
context.check_hostname = False
context.verify_mode = ssl.CERT_NONE
deadline = time.monotonic() + 30
while time.monotonic() < deadline:
    conn = http.client.HTTPSConnection(pairing["address"], pairing["port"], timeout=3, context=context)
    try:
        conn.connect()
        pin = hashlib.sha256(conn.sock.getpeercert(binary_form=True)).hexdigest()
        if not hmac.compare_digest(pin, pairing["certificateSha256"].lower()):
            raise SystemExit("Existing ControlHost certificate pin changed.")
        conn.request("GET", "/v1/version", headers={"Authorization": "Bearer " + pairing["token"]})
        response = conn.getresponse()
        if response.status == 200:
            result = json.loads(response.read())
            if result.get("schema") == 1 and result.get("version") == version:
                break
    except (OSError, http.client.HTTPException, ValueError):
        pass
    finally:
        conn.close()
    time.sleep(1)
else:
    raise SystemExit("The updated ControlHost did not answer with the expected version.")
PY
swapped=0
printf 'Installed xRemote ControlHost %s. Previous program: %s\n' "$version" "$backup/control_host.py"
