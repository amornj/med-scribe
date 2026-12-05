"""Exercise the actual offline ASR worker with a synthetic WAV fixture.

Usage: python tests/smoke_models.py APP_DIRECTORY MODEL_DIRECTORY PYTHON WAV [th|en]
No patient audio is included. Pass only a synthetic/public test fixture.
"""
import base64
import json
from pathlib import Path
import subprocess
import sys
import time
import wave


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    app, models, python, fixture = map(Path, sys.argv[1:5])
    mode = sys.argv[5] if len(sys.argv) > 5 else 'th'
    assert mode in ('th', 'en')
    with wave.open(str(fixture), "rb") as wav:
        assert (wav.getnchannels(), wav.getframerate(), wav.getsampwidth()) == (1, 16000, 2)
        pcm = wav.readframes(wav.getnframes())
        assert 1600 <= len(pcm) <= 25 * 32000
    worker = subprocess.Popen([str(python), "-B", "-u", str(app / "python" / "asr_worker.py"), str(models / "typhoon-ctx"), str(models / 'whisper-base-en')],
                              stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                              text=True, encoding="utf-8")
    def send(request):
        request.setdefault('mode', mode)
        worker.stdin.write(json.dumps(request, ensure_ascii=False) + "\n")
        worker.stdin.flush()
        line = worker.stdout.readline()
        if not line:
            raise RuntimeError("Worker stopped")
        response = json.loads(line)
        if "error" in response:
            raise RuntimeError(response["error"])
        assert response['mode'] == mode
        return response
    try:
        assert json.loads(worker.stdout.readline())["protocol"] == 1
        start = time.perf_counter()
        loaded = send({"op": "load"})
        expected = "typhoon-ai/typhoon-asr-qwen-0.6b-ctx" if mode == 'th' else 'openai/whisper-base.en'
        assert loaded["ready"] and loaded["model"] == expected
        print("ASR:", expected, "GPU:", loaded["gpu"], "load seconds:", round(time.perf_counter() - start, 2), flush=True)
        assert send({"op": "transcribe", "pcm": base64.b64encode(bytes(32000)).decode(), "terms": []})["text"] == ""
        for attempt in range(3 if mode == 'en' else 1):
            start = time.perf_counter()
            transcript = send({"op": "transcribe", "pcm": base64.b64encode(pcm).decode(), "terms": ["metformin", "hypertension", "chest pain", "HbA1c"]})["text"]
            elapsed = time.perf_counter() - start
            assert len(transcript.strip()) > 3
            print(json.dumps({'attempt': attempt + 1, 'audio_seconds': round(len(pcm) / 32000, 2), 'transcription_seconds': round(elapsed, 3), 'text': transcript}, ensure_ascii=False), flush=True)
        # Model errors must not break the protocol or corrupt the next recording.
        worker.stdin.write(json.dumps({"op": "transcribe", "mode": mode, "pcm": "not-base64", "terms": []}) + "\n")
        worker.stdin.flush()
        assert "error" in json.loads(worker.stdout.readline())
        assert send({"op": "transcribe", "pcm": base64.b64encode(bytes(32000)).decode(), "terms": []})["text"] == ""
        print("PASS: real CUDA load, silence, speech decoding, error recovery, repeated capture (not an accuracy evaluation)", flush=True)
    finally:
        worker.kill()
        worker.wait(timeout=15)


if __name__ == "__main__":
    main()
