"""Exercise the actual offline ASR worker with a synthetic WAV fixture.

Usage: python tests/smoke_models.py APP_DIRECTORY MODEL_DIRECTORY PYTHON WAV
No patient audio is included. Pass only a synthetic/public test fixture.
"""
import base64
import json
from pathlib import Path
import subprocess
import sys
import wave


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    app, models, python, fixture = map(Path, sys.argv[1:5])
    with wave.open(str(fixture), "rb") as wav:
        assert (wav.getnchannels(), wav.getframerate(), wav.getsampwidth()) == (1, 16000, 2)
        pcm = wav.readframes(wav.getnframes())
        assert 1600 <= len(pcm) <= 25 * 32000
    worker = subprocess.Popen([str(python), "-B", "-u", str(app / "python" / "asr_worker.py"), str(models / "typhoon-ctx")],
                              stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                              text=True, encoding="utf-8")
    def send(request):
        worker.stdin.write(json.dumps(request, ensure_ascii=False) + "\n")
        worker.stdin.flush()
        line = worker.stdout.readline()
        if not line:
            raise RuntimeError("Worker stopped")
        response = json.loads(line)
        if "error" in response:
            raise RuntimeError(response["error"])
        return response
    try:
        assert json.loads(worker.stdout.readline())["protocol"] == 1
        loaded = send({"op": "load"})
        assert loaded["ready"] and loaded["model"] == "typhoon-ai/typhoon-asr-qwen-0.6b-ctx"
        print("ASR GPU:", loaded["gpu"], flush=True)
        assert send({"op": "transcribe", "pcm": base64.b64encode(bytes(32000)).decode(), "terms": []})["text"] == ""
        transcript = send({"op": "transcribe", "pcm": base64.b64encode(pcm).decode(), "terms": ["metformin", "hypertension", "chest pain", "HbA1c"]})["text"]
        assert len(transcript.strip()) > 3
        print("Synthetic fixture transcript:", transcript, flush=True)
        # Model errors must not break the protocol or corrupt the next recording.
        worker.stdin.write(json.dumps({"op": "transcribe", "pcm": "not-base64", "terms": []}) + "\n")
        worker.stdin.flush()
        assert "error" in json.loads(worker.stdout.readline())
        assert send({"op": "transcribe", "pcm": base64.b64encode(bytes(32000)).decode(), "terms": []})["text"] == ""
        print("PASS: real CUDA load, silence, speech decoding, error recovery, repeated capture (not an accuracy evaluation)", flush=True)
    finally:
        worker.kill()
        worker.wait(timeout=15)


if __name__ == "__main__":
    main()
