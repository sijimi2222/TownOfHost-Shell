"""TOH-Shell ホスト許可サーバーを Cloudflare に上げる (2026-12-20)。

wrangler deploy は今のログイン権限では deployments を読めず失敗するので、
wrangler のログイン情報 (xdg.config/.wrangler/config/default.toml) で Workers の API を直接使う。
トークン・アカウントID・フレンドコードは画面に出さない。

  python deploy.py upload          worker.mjs を上げて workers.dev を有効にする
  python deploy.py set-allowlist   標準入力の許可リスト (カンマか改行区切り) をシークレットに入れる
  python deploy.py status          公開状態とシークレットの有無だけを表示する
"""
import json
import secrets
import sys
import tomllib
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parent
NAME = "toh-shell-host-permission"
COMPATIBILITY_DATE = "2026-12-18"
SECRET = "ALLOWED_FRIEND_CODES"
TOKEN = tomllib.loads((Path.home() / "AppData/Roaming/xdg.config/.wrangler/config/default.toml").read_text())["oauth_token"]


def call(url, method="GET", data=None, content_type=None):
    headers = {"Authorization": "Bearer " + TOKEN, "User-Agent": "TownOfHost-Shell-HostPermission-Deploy"}
    if content_type:
        headers["Content-Type"] = content_type
    try:
        with urlopen(Request(url, method=method, data=data, headers=headers), timeout=30) as response:
            parsed = json.loads(response.read(2 * 1024 * 1024))
    except HTTPError as error:
        try:
            errors = [(e.get("code"), e.get("message")) for e in json.loads(error.read()).get("errors", [])]
        except ValueError:
            errors = []
        raise SystemExit(f"CLOUDFLARE_API_HTTP_{error.code} {url.rsplit('/', 1)[-1]} {errors}")
    if not parsed.get("success"):
        raise SystemExit("CLOUDFLARE_API_UNSUCCESSFUL")
    return parsed["result"]


def script_base():
    accounts = call("https://api.cloudflare.com/client/v4/accounts")
    if len(accounts) != 1:
        raise SystemExit("ACCOUNT_NOT_UNIQUE")
    return f"https://api.cloudflare.com/client/v4/accounts/{accounts[0]['id']}/workers/scripts/{NAME}"


def upload(base):
    boundary = "shell-host-permission-" + secrets.token_hex(16)
    metadata = {"main_module": "worker.mjs", "compatibility_date": COMPATIBILITY_DATE, "keep_secrets": True}
    body = (f'--{boundary}\r\nContent-Disposition: form-data; name="metadata"\r\n'
            "Content-Type: application/json\r\n\r\n").encode() + json.dumps(metadata).encode() + b"\r\n"
    body += (f'--{boundary}\r\nContent-Disposition: form-data; name="worker.mjs"; filename="worker.mjs"\r\n'
             "Content-Type: application/javascript+module\r\n\r\n").encode() + (ROOT / "worker.mjs").read_bytes() + b"\r\n"
    body += f"--{boundary}--\r\n".encode()
    result = call(base, "PUT", body, f"multipart/form-data; boundary={boundary}")
    if result.get("id") != NAME:
        raise SystemExit("UPLOAD_RESULT_UNCONFIRMED")
    call(base + "/subdomain", "POST", json.dumps({"enabled": True, "previews_enabled": False}).encode(), "application/json")
    print("UPLOAD_OK")


def set_allowlist(base):
    text = sys.stdin.read().strip()
    call(base + "/secrets", "PUT", json.dumps({"name": SECRET, "text": text, "type": "secret_text"}).encode(), "application/json")
    count = len([c for c in text.replace(",", "\n").split() if c.strip()])
    print(f"ALLOWLIST_OK entries={count}")


def status(base):
    route = call(base + "/subdomain")
    names = sorted(s["name"] for s in call(base + "/secrets"))
    print(f"subdomain={route} secrets={names}")


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else ""
    base = script_base()
    {"upload": upload, "set-allowlist": set_allowlist, "status": status}.get(command, lambda _: sys.exit(__doc__))(base)
