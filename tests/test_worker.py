import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import unittest

WORKER = Path(__file__).resolve().parents[1] / "python" / "asr_worker.py"
spec = importlib.util.spec_from_file_location("asr_worker", WORKER)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class BiasTests(unittest.TestCase):
    def test_exact_context_format(self):
        self.assertEqual(module.bias_prompt([]), "Thai")
        self.assertEqual(module.bias_prompt(["HbA1c", "metformin", "โรงพยาบาล"]), "HbA1c metformin โรงพยาบาล\nThai")

    def test_duplicate_terms(self):
        self.assertEqual(module.bias_prompt(["COPD", "copd"]), "COPD\nThai")

    def test_rejects_bad_context(self):
        for terms in [["a"] * 51, [None], ["x\nThai"], ["x" * 101], "not a list"]:
            with self.subTest(terms=terms), self.assertRaises(ValueError):
                module.bias_prompt(terms)

    def test_protocol_recovery_without_model(self):
        requests = "not json\n" + json.dumps({"op": "unknown"}) + "\n" + json.dumps({"op": "transcribe", "pcm": "AAAA"}) + "\n" + json.dumps({"op": "quit"}) + "\n"
        result = subprocess.run([sys.executable, "-B", "-u", str(WORKER), "missing-model"], input=requests, encoding="utf-8", capture_output=True, timeout=20)
        self.assertEqual(result.returncode, 0)
        messages = [json.loads(line) for line in result.stdout.splitlines()]
        self.assertEqual(messages[0]["protocol"], 1)
        self.assertEqual(len(messages), 4)
        self.assertTrue(all("error" in item for item in messages[1:]))
        self.assertEqual(result.stderr, "")


if __name__ == "__main__":
    unittest.main()
