import unittest

from moore import participation, field, require_unique


class MooreTests(unittest.TestCase):
    def test_blank_minutes_are_not_a_dnp(self):
        row = dict(comment="", numMinutes="", points="0", fieldGoalsAttempted="0", foulsPersonal="0")
        self.assertEqual("unknown", participation(row, None))
        self.assertEqual("dnp", participation(dict(row, comment="DNP - Coach's Decision"), None))
        self.assertEqual("conflict", participation(dict(row, points="2", comment="DNP"), None))

    def test_zero_minutes_require_evidence(self):
        row = dict(comment="", numMinutes="0", points="0", fieldGoalsAttempted="0", foulsPersonal="0")
        self.assertEqual("unknown", participation(row, dict(possessions="0", pace="0")))
        self.assertEqual("played", participation(row, dict(possessions="1", pace="60")))
        self.assertEqual("played", participation(dict(row, points="7"), None))
        self.assertEqual("played", participation(dict(row, foulsPersonal="1"), None))

    def test_unrecorded_and_blank_are_distinct_from_zero(self):
        self.assertEqual({"state": "Unrecorded"}, field("0", available=False))
        self.assertEqual({"state": "Unknown"}, field(""))
        self.assertEqual({"state": "Recorded", "value": 0}, field("0"))

    def test_duplicate_keys_cannot_silently_replace_a_row(self):
        with self.assertRaises(ValueError):
            require_unique([{"id": 42}, {"id": 42}], "id")
