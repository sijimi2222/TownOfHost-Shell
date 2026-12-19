"""Local SeasonData reader/exporter. Input contract: docs/SEASON_POINTS_SPEC.md v0.2.

No network, dependencies, game writes, score calculation, or automatic publication.
Raw data belongs ONLY in --private-store, never in the website checkout.
"""
import argparse
import csv
import hashlib
import html
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile
import time
from datetime import datetime, timedelta, timezone

JST = timezone(timedelta(hours=9))
MONTH = r"20[0-9]{2}-(?:0[1-9]|1[0-2])"
ID = r"[0-9a-f]{12}"
OWNER = ".season-points-owned"
MAX_FILE = 64 * 1024 * 1024


class DataError(Exception):
    """Messages are fixed codes: never echo private input."""


def require(ok, code="INVALID_SEASON_DATA"):
    if not ok:
        raise DataError(code)


def text(value):
    require(isinstance(value, str) and len(value) <= 1000)
    return value


def integer(value, minimum=0, maximum=2**31-1):
    require(type(value) is int and minimum <= value <= maximum)
    return value


def boolean(value):
    require(type(value) is bool)
    return value


def date(value, optional=False):
    if optional and value is None:
        return None
    require(isinstance(value, str) and re.fullmatch(r"20[0-9]{2}-[0-9]{2}-[0-9]{2}", value))
    try:
        datetime.strptime(value, "%Y-%m-%d")
    except ValueError:
        raise DataError("INVALID_DATE") from None
    return value


def stamp(value):
    require(isinstance(value, str))
    try:
        result = datetime.fromisoformat(value)
        require(result.utcoffset() == timedelta(hours=9), "EXPECTED_JST_TIMESTAMP")
        return result
    except ValueError:
        raise DataError("INVALID_TIMESTAMP") from None


def season_now(now=None):
    return ((now or datetime.now(JST)).astimezone(JST) - timedelta(hours=5)).strftime("%Y-%m")


def no_duplicates(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, "DUPLICATE_JSON_PROPERTY")
        result[key] = value
    return result


def decode(raw):
    try:
        require(not raw.startswith(b"\xef\xbb\xbf"), "UTF8_BOM_NOT_ALLOWED")
        return json.loads(raw.decode("utf-8"), object_pairs_hook=no_duplicates,
                          parse_constant=lambda _: require(False))
    except (ValueError, UnicodeError):
        raise DataError("INVALID_JSON") from None


def encode(value):
    return (json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n").encode("utf-8")


def header(data, filename_season=None):
    require(isinstance(data, dict))
    require(type(data.get("schemaVersion")) is int and data["schemaVersion"] == 1,
            "UNSUPPORTED_SCHEMA_VERSION")
    season = data.get("season")
    require(isinstance(season, str) and re.fullmatch(MONTH, season))
    require(filename_season is None or filename_season == season, "SEASON_FILENAME_MISMATCH")
    require(isinstance(data.get("players"), list))


def summary(player):
    require(isinstance(player, dict))
    pid = player.get("publicId")
    require(isinstance(pid, str) and re.fullmatch(ID, pid), "INVALID_PUBLIC_ID")
    points = integer(player.get("seasonPoints"))
    rank = player.get("seasonRank")
    require((points == 0 and rank is None) or
            (points > 0 and type(rank) is int and rank > 0), "INVALID_RANK")
    if rank is not None:
        integer(rank, minimum=1)
    return dict(publicId=pid, name=text(player.get("name")),
                hidden=boolean(player.get("hidden")), seasonPoints=points, seasonRank=rank)


def role_id(value):
    require(isinstance(value, str) and re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{0,99}", value),
            "INVALID_ROLE_NAME")
    return value


def public_player(player):
    result = summary(player)
    a, m, o = player["attendance"], player["matches"], player["omikuji"]
    result["attendance"] = dict(totalDays=integer(a["totalDays"]), streakDays=integer(a["streakDays"]),
                               firstDay=date(a["firstDay"], True), lastDay=date(a["lastDay"], True))
    result["matches"] = dict(played=integer(m["played"]), won=integer(m["won"]))
    require(m["won"] <= m["played"])
    result["mastery"] = []
    roles = set()
    for item in player["mastery"]:
        role = role_id(item["role"])
        require(role not in roles, "DUPLICATE_ROLE")
        roles.add(role)
        played, won = integer(item["played"]), integer(item["won"])
        require(won <= played)
        result["mastery"].append(dict(role=role, played=played, won=won,
                                     stars=integer(item["stars"], maximum=5)))
    require(o["lastResult"] is None or o["lastResult"] in ["大吉", "中吉", "小吉", "凶", "大凶"])
    result["omikuji"] = dict(lastDay=date(o["lastDay"], True),
                            lastResult=o["lastResult"], pendingPoints=integer(o["pendingPoints"]))
    return result


def role_names(csv_path):
    result = {}
    with Path(csv_path).open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.reader(stream)
        columns = next(rows)
        require("11" in columns, "JAPANESE_COLUMN_NOT_FOUND")
        index = columns.index("11")
        for row in rows:
            if len(row) > index and re.fullmatch(r"[A-Za-z][A-Za-z0-9_]{0,99}", row[0]):
                name = html.unescape(re.sub(r"<[^>]*>", "", row[index])).strip()
                if name:
                    result[row[0]] = name.replace("\\n", " ")
    return result


def sanitize(raw_files, translations):
    """Whitelist output. Events are validation/privacy input, never public output."""
    current = decode(raw_files["players.json"])
    header(current)
    updated = stamp(current["updatedAt"])
    current_players, hidden, identities, private_tokens = [], set(), {}, set()
    for player in current["players"]:
        item = public_player(player)
        key = text(player["key"])
        require(key.startswith(("fc:", "puid:")) and len(key) > 3, "INVALID_PRIVATE_KEY")
        pid = item["publicId"]
        require(pid not in identities, "DUPLICATE_PUBLIC_ID")
        require(key not in identities.values(), "DUPLICATE_PRIVATE_KEY")
        identities[pid] = key
        private_tokens.update([key, key.split(":", 1)[1]])
        current_players.append(item)
        if item["hidden"]:
            hidden.add(pid)
    events = []
    for name, raw in sorted(raw_files.items()):
        if not name.startswith("events/"):
            continue
        require(not raw or raw.endswith(b"\n"), "EVENT_WRITE_IN_PROGRESS_RETRY")
        for line in raw.splitlines():
            require(0 < len(line) <= 1024 * 1024, "INVALID_EVENT_LINE")
            e = decode(line)
            require(isinstance(e, dict) and type(e.get("schemaVersion")) is int and e["schemaVersion"] == 1,
                    "UNSUPPORTED_EVENT_SCHEMA")
            at = stamp(e["at"])
            kind = e.get("type")
            require(kind in ["match", "mastery_up", "attendance", "omikuji", "visibility", "season_end"],
                    "UNKNOWN_EVENT_TYPE")
            # The game's season_end event is global and has no player identity.
            if kind == "season_end":
                require(isinstance(e.get("season"), str) and re.fullmatch(MONTH, e["season"]))
                continue
            pid, key = e.get("publicId"), text(e.get("key"))
            require(isinstance(pid, str) and re.fullmatch(ID, pid), "INVALID_EVENT_PUBLIC_ID")
            require(key.startswith(("fc:", "puid:")) and len(key) > 3, "INVALID_PRIVATE_KEY")
            require(pid not in identities or identities[pid] == key, "IDENTITY_MISMATCH")
            identities[pid] = key
            private_tokens.update([key, key.split(":", 1)[1]])
            if kind == "visibility":
                events.append((at, pid, boolean(e["hidden"])))
            else:
                integer(e["points"], minimum=-(2**31))
                if kind in ["match", "mastery_up"]:
                    role_id(e["role"])
                if kind == "match":
                    boolean(e["won"])
                    require(isinstance(e["matchId"], str) and re.fullmatch(r"20\d{2}-\d{2}-\d{2}-\d{6}", e["matchId"]))
                if kind == "mastery_up":
                    integer(e["stars"], maximum=5)
                if kind == "attendance":
                    integer(e["totalDays"])
                    integer(e["streakDays"])
                if kind == "omikuji":
                    require(e["result"] in ["大吉", "中吉", "小吉", "凶", "大凶"])
    # A newer hide can veto a stale players.json; it cannot re-expose hidden:true.
    current_ids = {p["publicId"] for p in current_players}
    latest = {}
    for at, pid, value in sorted(events):
        if pid not in current_ids or at >= updated:
            latest[pid] = value
    hidden.update(pid for pid, value in latest.items() if value)
    public = {"players.json": dict(schemaVersion=1, season=current["season"],
                                   updatedAt=current["updatedAt"],
                                   players=[p for p in current_players if p["publicId"] not in hidden])}
    for name, raw in sorted(raw_files.items()):
        if not name.startswith("seasons/"):
            continue
        past = decode(raw)
        header(past, Path(name).stem)
        stamp(past["closedAt"])
        rows, ids = [], set()
        for player in past["players"]:
            item = summary(player)
            require(item["publicId"] not in ids, "DUPLICATE_ARCHIVE_PUBLIC_ID")
            ids.add(item["publicId"])
            if not item["hidden"] and item["publicId"] not in hidden:
                rows.append(item)
        public[name] = dict(schemaVersion=1, season=past["season"], closedAt=past["closedAt"], players=rows)
    used_roles = {m["role"] for p in public["players.json"]["players"] for m in p["mastery"]}
    public["roles-ja.json"] = {role: translations[role] for role in sorted(used_roles) if role in translations}
    output = {name: encode(value) for name, value in public.items()}
    joined = b"\n".join(output.values()).decode("utf-8")
    # Catch a raw identity accidentally placed in a name or translated label.
    require(not any(token in joined for token in private_tokens if token), "PRIVATE_ID_IN_PUBLIC_TEXT")
    require(not re.search(r'(?:fc:|puid:)|"key"\s*:', joined, re.I), "PRIVATE_FIELD_IN_PUBLIC_OUTPUT")
    return output


def check_links(path):
    path = Path(os.path.abspath(path))
    for item in [path, *path.parents]:
        require(not item.is_symlink() and not os.path.isjunction(item), "LINK_PATH_NOT_ALLOWED")
    return path.resolve()


def disjoint(*paths):
    for i, first in enumerate(paths):
        for second in paths[i+1:]:
            require(first != second and first not in second.parents and second not in first.parents,
                    "INPUT_STORAGE_OUTPUT_MUST_BE_SEPARATE")


def collect(source):
    source = check_links(source)
    require(source.is_dir(), "SEASON_DATA_NOT_FOUND")
    files = [source / "players.json"]
    for folder, pattern in [("events", r"20\d{2}-\d{2}-\d{2}\.jsonl"), ("seasons", MONTH + r"\.json")]:
        directory = check_links(source / folder)
        if directory.exists():
            require(directory.is_dir(), "EXPECTED_DIRECTORY")
            files += sorted(p for p in directory.iterdir() if re.fullmatch(pattern, p.name))
    result = {}
    for file in files:
        check_links(file)
        require(file.is_file() and file.stat().st_size <= MAX_FILE, "INVALID_OR_OVERSIZED_SOURCE")
        result[file.relative_to(source).as_posix()] = file.read_bytes()
    return result


def stable_read(source):
    for _ in range(3):
        first = collect(source)
        time.sleep(0.05)
        if first == collect(source) and all(not n.startswith("events/") or not b or b.endswith(b"\n")
                                          for n, b in first.items()):
            return first
    raise DataError("SOURCE_CHANGING_RETRY_AFTER_MATCH")


def write_tree(directory, files):
    directory.mkdir(parents=True, exist_ok=True)
    for name, raw in files.items():
        target = directory / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(raw)


def managed_tree(path, files, kind):
    """Replace only an explicitly owned output tree, with rollback on rename failure."""
    path = check_links(path)
    marker = encode({"tool": "TOH-Shell-season-points", "kind": kind})
    if path.exists():
        require(path.is_dir() and (path / OWNER).is_file() and
                (path / OWNER).read_bytes() == marker, "OUTPUT_NOT_OWNED")
        for item in path.rglob("*"):
            check_links(item)
    path.parent.mkdir(parents=True, exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix="." + path.name + "-stage-", dir=path.parent))
    old = path.with_name("." + path.name + "-previous-" + str(time.time_ns()))
    try:
        write_tree(stage, {**files, OWNER: marker})
        if path.exists():
            path.rename(old)
        try:
            stage.rename(path)
        except OSError:
            if old.exists():
                old.rename(path)
            raise
        if old.exists():
            shutil.rmtree(old)  # validated same-parent owned tree, no links
    finally:
        if stage.exists():
            shutil.rmtree(stage)


def sync(source, private_store, public_output, csv_path, demo=False):
    source, private_store, public_output = map(check_links, (source, private_store, public_output))
    disjoint(source, private_store, public_output)
    private_store.mkdir(parents=True, exist_ok=True)
    ignore = private_store / ".gitignore"
    if not ignore.exists():
        ignore.write_bytes(b"*\n!.gitignore\n")
    lock = private_store / ".import.lock"
    try:
        descriptor = os.open(lock, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
    except FileExistsError:
        raise DataError("IMPORT_ALREADY_RUNNING") from None
    try:
        os.close(descriptor)
        raw = stable_read(source)
        output = sanitize(raw, role_names(csv_path))
        digest = hashlib.sha256(b"".join(n.encode() + b"\0" + hashlib.sha256(b).digest()
                                        for n, b in sorted(raw.items()))).hexdigest()
        backup = check_links(private_store / "backups" / digest)
        if not backup.exists():
            managed_tree(backup, raw, "raw-backup")
        else:
            # Verify an existing backup rather than silently trusting a damaged copy.
            require((backup / OWNER).read_bytes() == encode({"tool": "TOH-Shell-season-points", "kind": "raw-backup"}),
                    "BACKUP_NOT_OWNED")
            require(collect(backup) == raw, "BACKUP_VERIFICATION_FAILED")
        managed_tree(private_store / "current", raw, "raw-current")
        if demo:
            output[".demo"] = b"Synthetic test data only\n"
        managed_tree(public_output, output, "public")
        check_links(private_store / "last-import.json").write_bytes(encode({
            "schemaVersion": 1, "importedAt": datetime.now(JST).isoformat(),
            "sha256": digest, "files": len(raw), "demo": demo}))
        return {"status": "OK", "sourceFiles": len(raw), "backup": digest,
                "publicPlayers": len(decode(output["players.json"])["players"]), "demo": demo}
    finally:
        lock.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", default=str(Path.home() / "AppData/LocalLow/Innersloth/Among Us/TownOfHost-Shell/SeasonData"))
    parser.add_argument("--private-store", required=True)
    parser.add_argument("--public-output", required=True)
    parser.add_argument("--strings", default=str(Path(__file__).resolve().parents[2] / "Resources/string.csv"))
    parser.add_argument("--demo", action="store_true", help="Mark synthetic data; never use with real host records")
    args = parser.parse_args()
    try:
        print(json.dumps(sync(args.source, args.private_store, args.public_output, args.strings, args.demo),
                         ensure_ascii=False))
    except (DataError, KeyError, TypeError, OSError) as error:
        print("Season import stopped: " + (str(error) if isinstance(error, DataError) else "INVALID_OR_UNREADABLE_DATA"),
              file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
