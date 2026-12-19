"""Create fictional v0.2 SeasonData. Never merge this into real host data."""
import argparse
import hashlib
from pathlib import Path
from season_points import encode, require, check_links


def fixture():
    def person(index, name, points, rank, hidden=False):
        key = "fc:season-demo-" + str(index) + "#0000"
        return dict(key=key, publicId=hashlib.sha256(key.encode()).hexdigest()[:12],
                    name=name, hidden=hidden, seasonPoints=points, seasonRank=rank,
                    attendance=dict(totalDays=12 + index, streakDays=3, firstDay="2026-11-01", lastDay="2026-12-16"),
                    matches=dict(played=40, won=15),
                    mastery=[dict(role="TrainDriver", played=12, won=8, stars=3),
                             dict(role="NiceGuesser", played=3, won=1, stars=1)],
                    omikuji=dict(lastDay="2026-12-16", lastResult="大吉", pendingPoints=0))
    players = [person(1, "こはく（試し用）", 420, 1),
               person(2, "非公開テスト専用", 350, 2, True),
               person(3, "しおかぜ（試し用）", 245, 3),
               person(4, "しおかぜ（試し用）", 245, 3),
               person(5, "つき（試し用）", 0, None)]
    current = dict(schemaVersion=1, season="2026-12", updatedAt="2026-12-16T22:41:05+09:00", players=players)
    past = dict(schemaVersion=1, season="2026-11", closedAt="2026-12-01T21:00:00+09:00",
                players=[{k: p[k] for k in ["publicId", "name", "hidden", "seasonPoints", "seasonRank"]}
                         for p in players])
    # An old public record must also disappear when the player is hidden now.
    past["players"][1]["hidden"] = False
    events = [
        dict(schemaVersion=1, at="2026-12-16T22:41:05+09:00", type="match",
             key=players[0]["key"], publicId=players[0]["publicId"],
             matchId="2026-12-16-224105", role="TrainDriver", won=True, points=15),
        dict(schemaVersion=1, at="2026-12-16T22:41:05+09:00", type="visibility",
             key=players[1]["key"], publicId=players[1]["publicId"], hidden=True)]
    return {"players.json": encode(current), "seasons/2026-11.json": encode(past),
            "events/2026-12-16.jsonl": b"".join(encode(e).replace(b"\n", b"") + b"\n" for e in events)}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True)
    directory = check_links(parser.parse_args().output)
    require(not directory.exists(), "DEMO_TARGET_MUST_NOT_EXIST")
    for name, raw in fixture().items():
        target = directory / name
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(raw)
    print("SYNTHETIC_SEASON_DATA_CREATED")
