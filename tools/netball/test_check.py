"""Exercise the check runner entirely with synthetic reports and temporary files."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import check


class CheckTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.run_dir = Path(folder.name)

    def report(self, cases, info="", **attributes):
        path = self.run_dir / "solution.trx"
        stats = {"total": len(cases), "failed": cases.count("Failed"), **attributes}
        counters = " ".join(f'{k}="{v}"' for k, v in stats.items())
        rows = "".join(
            f'<UnitTestResult testName="Test{i}" outcome="{status}">'
            '<Output><ErrorInfo><Message>mismatch</Message></ErrorInfo></Output></UnitTestResult>'
            for i, status in enumerate(cases))
        path.write_text(f'<TestRun xmlns="urn:test"><Results>{rows}</Results>'
                        f'<ResultSummary><Counters {counters}/>{info}</ResultSummary></TestRun>')
        return path

    def test_ordinary_xunit_failure_uses_error_run_info(self):
        error = '<RunInfo outcome="Error"><Text>[xUnit.net] Test1 [FAIL]</Text></RunInfo>'
        results = check.test_results(self.report(["Passed", "Failed"], error), 1)
        self.assertEqual(results, {"Test0": "Passed", "Test1": "Failed: mismatch"})

    def test_empty_aborted_and_partial_reports_are_blocked(self):
        for cases, stats in [([], {}), (["Passed"], {"aborted": 1}), (["Passed"], {"total": 2})]:
            with self.subTest(stats=stats), self.assertRaises(ValueError):
                check.test_results(self.report(cases, **stats), 0)

    def test_runner_error_with_an_assertion_failure_is_blocked(self):
        error = '<RunInfo outcome="Error"><Text>Testhost disconnected</Text></RunInfo>'
        with self.assertRaises(ValueError):
            check.test_results(self.report(["Failed"], error), 1)

    def test_same_count_can_hide_different_failures(self):
        before = {"A": "Failed: old", "B": "Passed", "C": "Failed: old"}
        after = {"A": "Passed", "B": "Failed: new", "C": "Failed: different"}
        self.assertEqual(["B", "C"], check.regressions(before, after))

    def test_disappeared_or_skipped_tests_are_flagged(self):
        before = {"A": "Passed", "B": "Passed"}
        self.assertEqual(["A", "B"], check.regressions(before, {"A": "NotExecuted"}))

    def test_failed_focus_stops_broad_run(self):
        with patch.object(check, "backend", return_value={"A": "Failed: mismatch"}) as run:
            with self.assertRaises(ValueError):
                check.run_checks(self.run_dir, "backend", "A")
            run.assert_called_once_with(self.run_dir, "A")

    def test_repair_cannot_remove_focus_or_failed_theory_row(self):
        base = {"app": str(check.APP), "scope": "backend", "checks": {"A": "Passed"}}
        (self.run_dir / "baseline.json").write_text(json.dumps(base))
        with patch.object(check, "backend", return_value={"A": "Passed", "A(2)": "Failed: bug"}):
            with self.assertRaisesRegex(ValueError, "Focused checks"):
                check.verify(self.run_dir, "A")
        with patch.object(check, "backend", return_value={"A": "Passed"}):
            for focus in (None, "B"):
                with self.assertRaisesRegex(ValueError, "same focus"):
                    check.verify(self.run_dir, focus)
            with self.assertRaisesRegex(ValueError, "disappeared"):
                check.verify(self.run_dir, "A")

    def test_second_attempt_can_fix_failure_but_third_is_blocked(self):
        base = {"app": str(check.APP), "scope": "backend", "checks": {"A": "Passed"}}
        (self.run_dir / "baseline.json").write_text(json.dumps(base))
        with patch.object(check, "run_checks", side_effect=[{"A": "Failed: bug"}, {"A": "Passed"}]):
            self.assertEqual(check.verify(self.run_dir, "A"), 1)
            self.assertEqual(check.verify(self.run_dir, "A"), 0)
            with self.assertRaisesRegex(ValueError, "budget exhausted"):
                check.verify(self.run_dir, "A")

    def test_unchanged_frontend_errors_still_return_nonzero(self):
        base = {"app": str(check.APP), "scope": "frontend", "checks": {"frontend/types": "Exit 2: abcd"}}
        (self.run_dir / "baseline.json").write_text(json.dumps(base))
        with patch.object(check, "run_checks", return_value=base["checks"]):
            self.assertEqual(check.verify(self.run_dir, None), 1)


if __name__ == "__main__":
    unittest.main()
