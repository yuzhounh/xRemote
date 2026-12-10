#!/usr/bin/env python3
"""xRemote ControlHost for macOS: the read-only hardware and storage part of the ControlHost HTTPS API.

Sessions, remote-access probing and disconnects are Windows (WTS) features and return 404 here.
Requires only the Python 3.7+ standard library and the system openssl, sysctl, diskutil and system_profiler.
"""
import datetime, errno, hashlib, hmac, ipaddress, json, os, platform, plistlib, re, secrets, socket, ssl, subprocess, sys, tempfile, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

CACHE_SECONDS = 30
VERSION = "2.0.0"
MAX_CONNECTIONS = 16
RELEASES = {11: "Big Sur", 12: "Monterey", 13: "Ventura", 14: "Sonoma", 15: "Sequoia", 26: "Tahoe"}


def run(*args, timeout=15):
    return subprocess.run(args, check=True, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=timeout).stdout


def text(*args):
    return run(*args).decode("utf-8", "replace").strip()


def iso(seconds):
    return datetime.datetime.fromtimestamp(seconds, datetime.timezone.utc).isoformat()


def machine_name():
    try: return text("/usr/sbin/scutil", "--get", "LocalHostName")
    except Exception: return socket.gethostname().split(".")[0]


def section(issues, name, read, default=None):
    try: return read()
    except Exception:
        issues.append(name)
        return default


def storage(issues):
    def disks():
        result = []
        for name in plistlib.loads(run("/usr/sbin/diskutil", "list", "-plist", "internal", "physical")).get("WholeDisks", []):
            info = plistlib.loads(run("/usr/sbin/diskutil", "info", "-plist", name))
            result.append({"index": int(re.sub(r"\D", "", name)), "model": (info.get("MediaName") or "").strip(),
                           "sizeBytes": info.get("TotalSize") or info.get("Size")})
        return sorted(result, key=lambda d: d["index"])

    def volumes():
        rows, seen = [], set()

        def add(mountpoint, label, filesystem, numbers):
            if mountpoint in seen: return
            seen.add(mountpoint)
            stat = os.statvfs(mountpoint)
            rows.append({"drive": mountpoint, "label": label, "fileSystem": filesystem,
                         "sizeBytes": stat.f_blocks * stat.f_frsize, "freeBytes": stat.f_bavail * stat.f_frsize,
                         "diskNumbers": numbers})

        info = plistlib.loads(run("/usr/sbin/diskutil", "info", "-plist", "/"))
        # APFS volumes share their container's space, so the root volume reports the container's size and free space.
        stores = [s.get("APFSPhysicalStore", "") for s in info.get("APFSPhysicalStores", [])] or [info.get("ParentWholeDisk", "")]
        numbers = sorted({int(m.group(1)) for m in (re.match(r"disk(\d+)", s) for s in stores) if m})
        add("/", info.get("VolumeName", ""), info.get("FilesystemName") or info.get("FilesystemType", ""), numbers)
        for line in text("/sbin/mount").splitlines():
            parts = line.split(" on ", 1)
            if len(parts) != 2 or " (" not in parts[1]: continue
            mountpoint, rest = parts[1].split(" (", 1)
            flags = [flag.strip() for flag in rest.rstrip(")").split(",")]
            if "local" not in flags or not mountpoint.startswith("/Volumes/"): continue
            try:
                device = parts[0].rsplit("/", 1)[-1]
                match = re.match(r"disk(\d+)", device)
                add(mountpoint, os.path.basename(mountpoint), flags[0], [int(match.group(1))] if match else [])
            except OSError:
                continue
        return rows

    return section(issues, "Disks", disks, []), section(issues, "Volumes", volumes, [])


def hardware(storage_only):
    issues = []
    data = {"schema": 1, "machine": machine_name(), "observedAt": iso(time.time())}
    data["disks"], data["volumes"] = storage(issues)
    if storage_only:
        data["unavailable"] = sorted(set(issues))
        return data

    def model():
        item = plistlib.loads(run("/usr/sbin/system_profiler", "-xml", "SPHardwareDataType"))[0]["_items"][0]
        return " · ".join(v for v in (item.get("machine_name", ""), item.get("machine_model", "")) if v)

    def system():
        version = text("/usr/bin/sw_vers", "-productVersion")
        boot = int(re.search(r"sec = (\d+)", text("/usr/sbin/sysctl", "-n", "kern.boottime")).group(1))
        return {"name": "macOS", "version": version, "displayVersion": RELEASES.get(int(version.split(".")[0]), ""),
                "build": text("/usr/bin/sw_vers", "-buildVersion"), "architecture": platform.machine(), "lastBootAt": iso(boot)}

    def cpu():
        sysctl = lambda name: text("/usr/sbin/sysctl", "-n", name)
        return {"models": [re.sub(r"\s+", " ", sysctl("machdep.cpu.brand_string"))], "sockets": int(sysctl("hw.packages")),
                "cores": int(sysctl("hw.physicalcpu")), "threads": int(sysctl("hw.logicalcpu"))}

    def gpus():
        items = plistlib.loads(run("/usr/sbin/system_profiler", "-xml", "SPDisplaysDataType"))[0]["_items"]
        return sorted({i.get("sppci_model", "").strip() for i in items} - {""})

    data["model"] = section(issues, "Model", model, "")
    data["os"] = section(issues, "System", system)
    data["cpu"] = section(issues, "CPU", cpu)
    data["memoryBytes"] = section(issues, "Memory", lambda: int(text("/usr/sbin/sysctl", "-n", "hw.memsize")))
    data["gpus"] = section(issues, "GPU", gpus, [])
    data["unavailable"] = sorted(set(issues))
    return data


class InventoryProbe:
    def __init__(self):
        self.gate = threading.Lock()
        self.hardware_cached, self.hardware_at = None, 0.0
        self.storage_cached, self.storage_at = None, 0.0

    def read(self, storage_only, refresh):
        with self.gate:
            now = time.monotonic()
            if not refresh:
                if storage_only and self.storage_cached is not None and now - self.storage_at < CACHE_SECONDS:
                    return self.storage_cached
                if not storage_only and self.hardware_cached is not None and now - self.hardware_at < CACHE_SECONDS:
                    return self.hardware_cached
            data = hardware(storage_only)
            payload = json.dumps(data).encode()
            collected = time.monotonic()
            if storage_only:
                self.storage_cached, self.storage_at = payload, collected
            else:
                self.hardware_cached, self.hardware_at = payload, collected
                if data.get("disks") or data.get("volumes"):
                    self.storage_cached, self.storage_at = payload, collected
            return payload


class Handler(BaseHTTPRequestHandler):
    server_version, sys_version, timeout = "xRemoteControl", "", 10
    expected = b""
    inventory = InventoryProbe()

    def setup(self):
        # Only the EasyTier network gets a TLS handshake; it runs here, in the request thread, under the timeout.
        if ipaddress.ip_address(self.client_address[0]) not in self.server.allowed_network: raise ConnectionAbortedError
        super().setup()
        self.connection.do_handshake()

    def log_message(self, *args):
        pass

    def reply(self, status, body=b""):
        self.send_response(status)
        self.send_header("Cache-Control", "no-store")
        if body: self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def authorized(self):
        auth = self.headers.get("Authorization", "")
        return len(auth) <= 128 and hmac.compare_digest(hashlib.sha256(auth.encode("utf-8", "replace")).digest(), self.expected)

    def do_GET(self):
        if not self.authorized(): return self.reply(401)
        url = urlsplit(self.path)
        if url.path == "/v1/version":
            body = {"schema": 1, "version": VERSION, "monitoring": False,
                    "certificateNotAfter": getattr(self.server, "certificate_not_after", "")}
            return self.reply(200, json.dumps(body).encode())
        if url.path not in ("/v1/hardware", "/v1/storage"): return self.reply(404)
        try:
            storage_only = url.path == "/v1/storage"
            refresh = parse_qs(url.query).get("refresh", [""])[0].lower() == "true"
            self.reply(200, self.inventory.read(storage_only, refresh))
        except Exception: self.reply(503, json.dumps({"message": "Hardware information unavailable; please refresh later"}).encode())

    def do_POST(self):
        self.reply(401 if not self.authorized() else 404)


class Server(ThreadingHTTPServer):
    daemon_threads = True
    certificate_not_after = ""

    def __init__(self, address, handler):
        super().__init__(address, handler)
        self.active, self.gate = 0, threading.Lock()

    def process_request(self, request, client_address):
        with self.gate:
            if self.active >= MAX_CONNECTIONS:
                try: request.close()
                except Exception: pass
                return
            self.active += 1
        try: super().process_request(request, client_address)
        except Exception:
            with self.gate: self.active -= 1
            raise

    def process_request_thread(self, request, client_address):
        try: super().process_request_thread(request, client_address)
        finally:
            with self.gate: self.active -= 1

    def handle_error(self, request, client_address):
        pass  # Rejected sources, failed handshakes and dropped clients are routine; nothing to log.


def generate_certificate(address, cert_path, key_path):
    with tempfile.NamedTemporaryFile("w", suffix=".cnf", delete=False) as conf:
        conf.write("[req]\ndistinguished_name=dn\nx509_extensions=ext\nprompt=no\n[dn]\nCN=xRemote Control\n[ext]\n"
                   f"subjectAltName=IP:{address}\nbasicConstraints=critical,CA:FALSE\n"
                   "keyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=critical,serverAuth\n")
    try:
        run("/usr/bin/openssl", "req", "-x509", "-newkey", "rsa:3072", "-nodes", "-sha256", "-days", "730", "-config", conf.name,
            "-keyout", key_path, "-out", cert_path, timeout=120)
    finally:
        os.unlink(conf.name)
    with open(cert_path) as f:
        return hashlib.sha256(ssl.PEM_cert_to_DER_cert(f.read())).hexdigest().upper()


def init(address, directory, port):
    ip = ipaddress.ip_address(address)
    if ip.is_unspecified or not 1024 <= port <= 65535: raise SystemExit("Invalid initialization parameters")
    os.makedirs(directory, mode=0o700, exist_ok=True)
    if os.listdir(directory): raise SystemExit("The configuration directory must be empty; existing pairings are not overwritten")
    old = os.umask(0o077)
    try:
        fingerprint = generate_certificate(address, os.path.join(directory, "server.crt"), os.path.join(directory, "server.key"))
        token = secrets.token_hex(32).upper()
        config = {"bindAddress": address, "port": port, "certificatePath": "server.crt", "keyPath": "server.key", "token": token}
        pairing = {"schema": 1, "address": address, "port": port, "certificateSha256": fingerprint, "token": token}
        for name, value in (("server.json", config), ("pairing.json", pairing)):
            with open(os.path.join(directory, name), "w") as f: json.dump(value, f, indent=2)
    finally:
        os.umask(old)
    print("Configuration created; the pairing file contains the management key, import it only into your own client.")


def rotate_cert(path):
    config_path = os.path.abspath(path)
    folder = os.path.dirname(config_path)
    with open(config_path) as f: config = json.load(f)
    token, address, port = config["token"], config["bindAddress"], int(config["port"])
    if len(token) != 64 or not re.fullmatch(r"[0-9A-Fa-f]{64}", token) or ipaddress.ip_address(address).is_unspecified or not 1024 <= port <= 65535:
        raise SystemExit("Invalid service configuration")
    cert_path = os.path.join(folder, config["certificatePath"])
    key_path = os.path.join(folder, config["keyPath"])
    pairing_path = os.path.join(folder, "pairing.json")
    if not os.path.isfile(cert_path) or not os.path.isfile(key_path) or not os.path.isfile(pairing_path):
        raise SystemExit("Missing service configuration")
    with open(cert_path, "rb") as f: cert_backup = f.read()
    with open(key_path, "rb") as f: key_backup = f.read()
    new_cert, new_key, new_pairing = cert_path + ".new", key_path + ".new", pairing_path + ".new"
    old = os.umask(0o077)
    try:
        fingerprint = generate_certificate(address, new_cert, new_key)
        pairing = {"schema": 1, "address": address, "port": port, "certificateSha256": fingerprint, "token": token}
        with open(new_pairing, "w") as f: json.dump(pairing, f, indent=2)
        os.replace(new_key, key_path)
        os.replace(new_cert, cert_path)
        os.replace(new_pairing, pairing_path)
    except Exception:
        for temp in (new_cert, new_key, new_pairing):
            if os.path.exists(temp):
                try: os.unlink(temp)
                except OSError: pass
        with open(key_path, "wb") as f: f.write(key_backup)
        with open(cert_path, "wb") as f: f.write(cert_backup)
        raise
    finally:
        os.umask(old)
    expires = text("/usr/bin/openssl", "x509", "-enddate", "-noout", "-in", cert_path).split("=", 1)[1]
    not_after = datetime.datetime.strptime(expires, "%b %d %H:%M:%S %Y %Z").replace(tzinfo=datetime.timezone.utc).isoformat()
    print(f"Certificate renewed; it expires {not_after}. Restart com.xremote.controlhost and import pairing.json again. The management key is unchanged.")


def serve(path):
    with open(path) as f: config = json.load(f)
    token, address, port = config["token"], config["bindAddress"], int(config["port"])
    bind_ip = ipaddress.IPv4Address(address)
    if len(token) != 64 or not re.fullmatch(r"[0-9A-Fa-f]{64}", token) or bind_ip.is_unspecified or not 1024 <= port <= 65535:
        raise SystemExit("Invalid service configuration")
    Handler.expected = hashlib.sha256(("Bearer " + token).encode()).digest()
    folder = os.path.dirname(os.path.abspath(path))
    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.minimum_version = ssl.TLSVersion.TLSv1_2
    certificate = os.path.join(folder, config["certificatePath"])
    context.load_cert_chain(certificate, os.path.join(folder, config["keyPath"]))
    expires = text("/usr/bin/openssl", "x509", "-enddate", "-noout", "-in", certificate).split("=", 1)[1]
    certificate_not_after = datetime.datetime.strptime(expires, "%b %d %H:%M:%S %Y %Z").replace(tzinfo=datetime.timezone.utc).isoformat()
    # EasyTier may still be starting after boot. Only a missing address is worth waiting for.
    for attempt in range(120):
        try:
            server = Server((address, port), Handler)
            break
        except OSError as ex:
            if ex.errno != errno.EADDRNOTAVAIL or attempt == 119: raise
            time.sleep(1)
    # Handler.setup performs the handshake, so a stalled client cannot block accept().
    server.allowed_network = ipaddress.IPv4Network((bind_ip, 24), strict=False)
    server.certificate_not_after = certificate_not_after
    server.socket = context.wrap_socket(server.socket, server_side=True, do_handshake_on_connect=False)
    server.serve_forever()


if __name__ == "__main__":
    if len(sys.argv) == 5 and sys.argv[1] == "--init": init(sys.argv[2], sys.argv[3], int(sys.argv[4]))
    elif len(sys.argv) == 3 and sys.argv[1] == "--rotate-cert": rotate_cert(sys.argv[2])
    elif len(sys.argv) == 2 and sys.argv[1] == "--inspect": print(json.dumps(hardware(False), ensure_ascii=False, indent=2))
    elif len(sys.argv) == 2 and sys.argv[1] == "--version": print(VERSION)
    elif len(sys.argv) == 3 and sys.argv[1] == "--config": serve(sys.argv[2])
    else: raise SystemExit("usage: control_host.py --init ADDRESS DIRECTORY PORT | --rotate-cert server.json | --config server.json | --inspect | --version")
