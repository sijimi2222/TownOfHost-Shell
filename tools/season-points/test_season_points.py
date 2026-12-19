import copy
import json
from pathlib import Path
import tempfile
import unittest
from datetime import datetime
from make_demo import fixture
from season_points import (sanitize, decode, encode, DataError, sync, write_tree,
                           season_now, role_names, disjoint)


class SeasonExternalTests(unittest.TestCase):
    def setUp(self):
        self.raw = fixture()
        self.translations = {"TrainDriver": "列車運転士", "NiceGuesser": "ナイスゲッサー"}
        self.players = decode(self.raw["players.json"])["players"]

    def change(self, mutate):
        data = decode(self.raw["players.json"])
        mutate(data)
        self.raw["players.json"] = encode(data)

    def test_private_identity_and_hidden_player_absent_everywhere(self):
        result = sanitize(self.raw, self.translations)
        rendered = b"".join(result.values()).decode()
        for p in self.players:
            self.assertNotIn(p["key"], rendered)
            self.assertNotIn(p["key"].split(":", 1)[1], rendered)
        self.assertNotIn('"key"', rendered)
        for value in [self.players[1]["publicId"], self.players[1]["name"]]:
            self.assertNotIn(value, rendered)
        self.assertFalse(any(n.startswith("events/") for n in result))

    def test_preserve_ties_gaps_zero_and_internal_role(self):
        output = sanitize(self.raw, self.translations)
        rows = decode(output["players.json"])["players"]
        self.assertEqual([p["seasonRank"] for p in rows], [1, 3, 3, None])
        self.assertEqual(rows[0]["mastery"][0]["role"], "TrainDriver")
        self.assertEqual(decode(output["roles-ja.json"])["TrainDriver"], "列車運転士")

    def test_allowlist_drops_future_private_properties(self):
        self.change(lambda d: d["players"][0].update(puid="PRIVATE_EXTRA", nested={"key": "PRIVATE_EXTRA"}))
        self.assertNotIn("PRIVATE_EXTRA", str(sanitize(self.raw, self.translations)))

    def test_identity_in_name_stops_export(self):
        self.change(lambda d: d["players"][0].update(name=self.players[0]["key"]))
        with self.assertRaisesRegex(DataError, "PRIVATE_ID"):
            sanitize(self.raw, self.translations)

    def test_new_visibility_hides_current_and_history(self):
        p = self.players[0]
        event = dict(schemaVersion=1, at="2026-12-16T22:42:00+09:00", type="visibility",
                     key=p["key"], publicId=p["publicId"], hidden=True)
        self.raw["events/2026-12-16.jsonl"] += encode(event).replace(b"\n", b"") + b"\n"
        self.assertNotIn(p["publicId"], str(sanitize(self.raw, self.translations)))

    def test_snapshot_hide_cannot_be_overridden_by_show_event(self):
        p = self.players[1]
        e = dict(schemaVersion=1, at="2026-12-16T22:42:00+09:00", type="visibility",
                 key=p["key"], publicId=p["publicId"], hidden=False)
        self.raw["events/2026-12-16.jsonl"] += encode(e).replace(b"\n", b"") + b"\n"
        self.assertNotIn(p["publicId"], str(sanitize(self.raw, self.translations)))

    def test_archived_only_player_visibility_is_also_honored(self):
        p = self.players[2]
        self.change(lambda d: d.update(players=[x for x in d["players"] if x["publicId"] != p["publicId"]]))
        e = dict(schemaVersion=1, at="2026-12-16T21:00:00+09:00", type="visibility",
                 key=p["key"], publicId=p["publicId"], hidden=True)
        self.raw["events/2026-12-16.jsonl"] += encode(e).replace(b"\n", b"") + b"\n"
        self.assertNotIn(p["publicId"], str(sanitize(self.raw, self.translations)))

    def test_partial_event_rejected_without_publishing(self):
        self.raw["events/2026-12-16.jsonl"] += b'{"schemaVersion":'
        with self.assertRaises(DataError):
            sanitize(self.raw, self.translations)

    def test_global_season_end_event_is_preserved_privately_only(self):
        self.raw["events/2026-12-16.jsonl"] += b'{"schemaVersion":1,"at":"2026-12-16T22:41:05+09:00","type":"season_end","season":"2026-11"}\n'
        self.assertEqual(len(sanitize(self.raw, self.translations)), 3)

    def test_bad_schema_duplicates_id_and_boolean_rejected(self):
        for mutate in [lambda d: d.update(schemaVersion=2),
                       lambda d: d["players"].append(copy.deepcopy(d["players"][0])),
                       lambda d: d["players"][0].update(hidden="false")]:
            with self.subTest():
                raw = fixture()
                data = decode(raw["players.json"])
                mutate(data)
                raw["players.json"] = encode(data)
                with self.assertRaises(DataError):
                    sanitize(raw, self.translations)
        with self.assertRaises(DataError):
            decode(b'{"hidden":true,"hidden":false}')

    def test_five_am_month_boundary(self):
        self.assertEqual(season_now(datetime.fromisoformat("2027-01-01T04:59:59+09:00")), "2026-12")
        self.assertEqual(season_now(datetime.fromisoformat("2027-01-01T05:00:00+09:00")), "2027-01")

    def test_real_csv_japanese_column(self):
        names = role_names(Path(__file__).resolve().parents[2] / "Resources/string.csv")
        self.assertEqual(names["TrainDriver"], "列車運転士")
        self.assertEqual(names["NiceGuesser"], "ナイスゲッサー")

    def test_backup_readonly_dedup_and_removal_of_stale_public_data(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            source, private, public = (root / x for x in ["SeasonData", "private", "public"])
            write_tree(source, self.raw)
            csv = root / "strings.csv"
            csv.write_text('id,0,11\nTrainDriver,Train Driver,列車運転士\nNiceGuesser,Guesser,ナイスゲッサー\n', encoding="utf8")
            first = sync(source, private, public, csv, True)
            again = sync(source, private, public, csv, True)
            self.assertEqual(first["backup"], again["backup"])
            self.assertEqual(len(list((private / "backups").iterdir())), 1)
            for name, raw in self.raw.items():
                self.assertEqual((source / name).read_bytes(), raw)
                self.assertEqual((private / "current" / name).read_bytes(), raw)
                self.assertEqual((private / "backups" / first["backup"] / name).read_bytes(), raw)
            data = decode(self.raw["players.json"])
            data["players"][0]["hidden"] = True
            (source / "players.json").write_bytes(encode(data))
            sync(source, private, public, csv, False)
            self.assertFalse((public / ".demo").exists())
            self.assertNotIn(self.players[0]["publicId"], (public / "players.json").read_text("utf8"))
            self.assertNotIn(self.players[0]["publicId"], (public / "seasons/2026-11.json").read_text("utf8"))

    def test_output_ownership_and_overlap(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            with self.assertRaises(DataError):
                disjoint(root, root / "public")
            write_tree(root / "input", self.raw)
            (root / "public").mkdir()
            keep = root / "public/keep.txt"
            keep.write_text("keep")
            csv = root / "strings.csv"
            csv.write_text("id,0,11\n", encoding="utf8")
            with self.assertRaisesRegex(DataError, "OUTPUT_NOT_OWNED"):
                sync(root / "input", root / "private", root / "public", csv)
            self.assertEqual(keep.read_text(), "keep")
            self.assertFalse((root / "private/.import.lock").exists())

    def test_partial_write_and_damaged_backup_do_not_replace_public_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            source, private, public = (root / x for x in ["input", "private", "public"])
            write_tree(source, self.raw)
            csv = root / "strings.csv"
            csv.write_text("id,0,11\n", encoding="utf8")
            first = sync(source, private, public, csv)
            previous = (public / "players.json").read_bytes()
            (source / "events/2026-12-16.jsonl").write_bytes(b'{"schemaVersion":')
            with self.assertRaises(DataError):
                sync(source, private, public, csv)
            self.assertEqual((public / "players.json").read_bytes(), previous)
            write_tree(source, self.raw)
            (private / "backups" / first["backup"] / "players.json").write_bytes(b"broken")
            with self.assertRaisesRegex(DataError, "BACKUP_VERIFICATION_FAILED"):
                sync(source, private, public, csv)
            self.assertEqual((public / "players.json").read_bytes(), previous)

    def test_existing_import_lock_stops_without_touching_public_data(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "private").mkdir()
            lock = root / "private/.import.lock"
            lock.write_text("other importer")
            with self.assertRaisesRegex(DataError, "IMPORT_ALREADY_RUNNING"):
                sync(root / "input", root / "private", root / "public", root / "unused.csv")
            self.assertEqual(lock.read_text(), "other importer")
            self.assertFalse((root / "public").exists())


if __name__ == "__main__":
    unittest.main()
