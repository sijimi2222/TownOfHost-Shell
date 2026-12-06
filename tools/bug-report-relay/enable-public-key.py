"""公開DLL用の受付キーを中継に登録し、DLLへ埋め込むファイルを作る。

使い方（repo の親フォルダーに前回の配備記録 bug-report-form-20261124/cloudflare-deploy がある前提）:
    python tools/bug-report-relay/enable-public-key.py            # 確認だけ（何も変更しない）
    python tools/bug-report-relay/enable-public-key.py --apply    # 中継を更新してキーを登録する

--apply で行うこと:
  1. repo の worker.mjs（公開用キーにも対応した版）を、稼働中と同じ変数・レート制限で中継へ上書きする。
     既存の Secret（DISCORD_BOT_TOKEN / REPORT_ACCESS_KEY）はそのまま残す。
  2. ランダムな公開用キーを作り、中継の Secret REPORT_PUBLIC_KEY に登録する。
  3. 同じキーを repo/Resources/BugReportPublicKey.txt に書く（.gitignore 済み。次のビルドでDLLに入る）。
  4. 公開用キーで中継の受付確認（投稿はしない）を行う。
キーの値は画面に表示しない。Cloudflare の認証は wrangler のログイン情報を使う。
"""
import json
import re
import secrets
import sys
import tomllib
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, urlopen

NAME = "toh-shell-bug-report-relay"
ENDPOINT = "https://toh-shell-bug-report-relay.toh-shell.workers.dev/v1/bug-reports"
EXISTING = {"DISCORD_BOT_TOKEN", "REPORT_ACCESS_KEY"}
WRANGLER_CONFIG = Path.home() / "AppData/Roaming/xdg.config/.wrangler/config/default.toml"


def main(apply):
    repo = Path(__file__).resolve().parents[2]
    stage = repo.parent / "bug-report-form-20261124" / "cloudflare-deploy"
    cfg = json.loads((stage / "wrangler.jsonc").read_text(encoding="utf-8-sig"))
    assert cfg["name"] == NAME and cfg["main"] == "worker.mjs"
    source = (repo / "tools/bug-report-relay/worker.mjs").read_bytes()
    assert b"REPORT_PUBLIC_KEY" in source, "worker.mjs が公開用キーに未対応"
    key_file = repo / "Resources/BugReportPublicKey.txt"
    token = tomllib.loads(WRANGLER_CONFIG.read_text(encoding="utf-8"))["oauth_token"]

    def call(url, method="GET", data=None, content_type=None):
        headers = {"Authorization": "Bearer " + token}
        if content_type:
            headers["Content-Type"] = content_type
        with urlopen(Request(url, method=method, data=data, headers=headers), timeout=20) as response:
            result = json.load(response)
        if not result.get("success"):
            raise ValueError("Cloudflare API が失敗を返しました")
        return result["result"]

    account = None
    for item in call("https://api.cloudflare.com/client/v4/accounts"):
        try:
            call(f"https://api.cloudflare.com/client/v4/accounts/{item['id']}/workers/scripts/{NAME}/settings")
            account = item["id"]
            break
        except HTTPError:
            continue
    if account is None:
        raise ValueError(f"{NAME} が見つかりません")
    base = f"https://api.cloudflare.com/client/v4/accounts/{account}/workers/scripts/{NAME}"

    names = {item["name"] for item in call(base + "/secrets")}
    print("現在のSecret名:", sorted(names))
    if not EXISTING <= names:
        raise ValueError("既存のSecretが想定と違うため中止します")
    if not apply:
        print("確認のみ。変更するには --apply を付けて実行してください。")
        return 0

    metadata = {"main_module": "worker.mjs", "compatibility_date": cfg["compatibility_date"],
                "keep_bindings": ["secret_text"],
                "bindings": [{"type": "plain_text", "name": k, "text": v} for k, v in cfg["vars"].items()]}
    for b in cfg["ratelimits"]:
        metadata["bindings"].append({"type": "ratelimit", "name": b["name"],
                                     "namespace_id": b["namespace_id"], "simple": b["simple"]})
    boundary = "shell-" + secrets.token_hex(16)
    data = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"metadata\"\r\n"
            "Content-Type: application/json\r\n\r\n").encode() + json.dumps(metadata).encode() + b"\r\n"
    data += (f"--{boundary}\r\nContent-Disposition: form-data; name=\"worker.mjs\"; filename=\"worker.mjs\"\r\n"
             "Content-Type: application/javascript+module\r\n\r\n").encode()
    data += source + f"\r\n--{boundary}--\r\n".encode()
    assert call(base, "PUT", data, f"multipart/form-data; boundary={boundary}")["id"] == NAME
    if not EXISTING <= {item["name"] for item in call(base + "/secrets")}:
        raise ValueError("更新後に既存のSecretが見つかりません")
    print("中継のコードを更新しました（既存のSecretは維持）。")

    key = secrets.token_urlsafe(36)  # 48文字、[A-Za-z0-9_-]
    assert re.fullmatch(r"[A-Za-z0-9_-]{32,128}", key)
    call(base + "/secrets", "PUT", json.dumps({"name": "REPORT_PUBLIC_KEY", "text": key, "type": "secret_text"}).encode(),
         "application/json")
    key_file.write_text(key, encoding="utf-8")
    print("公開用キーを登録し、", key_file, "に保存しました（値は表示しません）。")

    # Python標準のUser-Agentは Cloudflare に弾かれる(error 1010)ため名前を付ける
    request = Request(ENDPOINT, headers={"Authorization": "Bearer " + key, "User-Agent": "TownOfHost-Shell-BugReport"})
    try:
        with urlopen(request, timeout=20) as response:
            print("公開用キーでの受付確認:", response.status, json.load(response))
    except HTTPError as e:
        print("公開用キーでの受付確認に失敗:", e.code)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main("--apply" in sys.argv[1:]))
