import base64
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
        requests = '\n'.join(["not json"] + [json.dumps(item) for item in [
            {"op": "unknown"}, {"op": "transcribe", "pcm": "AAAA"},
            {"op": "transcribe", "mode": "en", "pcm": "AAAA"},
            {"op": "load", "mode": "auto"}, {"op": "quit"}]]) + '\n'
        result = subprocess.run([sys.executable, "-B", "-u", str(WORKER), "missing-model"], input=requests, encoding="utf-8", capture_output=True, timeout=20)
        self.assertEqual(result.returncode, 0)
        messages = [json.loads(line) for line in result.stdout.splitlines()]
        self.assertEqual(messages[0]["protocol"], 1)
        self.assertEqual(messages[0]['modes'], ['th', 'en'])
        self.assertEqual(len(messages), 6)
        self.assertTrue(all("error" in item for item in messages[1:]))
        self.assertIn('Load the th', messages[3]['error'])
        self.assertIn('Load the en', messages[4]['error'])
        self.assertEqual(result.stderr, "")

    def test_pcm_boundaries_and_invalid_requests(self):
        for length in [1600, 25 * 32000]:
            raw = bytes(length)
            self.assertEqual(module.decode_pcm(base64.b64encode(raw).decode()), raw)
        for value in [None, 'invalid', base64.b64encode(bytes(1598)).decode(),
                      base64.b64encode(bytes(1601)).decode(), base64.b64encode(bytes(25 * 32000 + 2)).decode()]:
            with self.subTest(value_length=len(value) if value else 0), self.assertRaises(ValueError):
                module.decode_pcm(value)

    def test_explicit_language_selection(self):
        self.assertEqual(module.language_mode('en'), 'en')
        self.assertEqual(module.language_mode('th'), 'th')
        for value in [None, '', 'auto', 'EN']:
            with self.subTest(value=value), self.assertRaises(ValueError):
                module.language_mode(value)


if __name__ == "__main__":
    unittest.main()
