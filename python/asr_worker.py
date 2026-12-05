"""Offline Typhoon Thai / Whisper English worker. PCM only in memory.

stdout is reserved for protocol messages. Imports and generation run with stdout
redirected to stderr so third party diagnostics cannot corrupt the pipe.
"""
import base64
import contextlib
import json
import os
from pathlib import Path
import sys

MODEL_ID = "typhoon-ai/typhoon-asr-qwen-0.6b-ctx"
ENGLISH_MODEL_ID = "openai/whisper-base.en"
MAX_SAMPLES = 25 * 16000


def language_mode(value):
    if value not in ('th', 'en'):
        raise ValueError('Choose Thai (th) or English (en) explicitly.')
    return value


def decode_pcm(pcm):
    if not isinstance(pcm, str) or len(pcm) > MAX_SAMPLES * 8 // 3 + 8:
        raise ValueError('Audio chunk exceeds 25 seconds.')
    raw = base64.b64decode(pcm, validate=True)
    if len(raw) % 2 or not 1600 <= len(raw) <= MAX_SAMPLES * 2:
        raise ValueError('Expected 16 kHz mono PCM16, 0.05–25 seconds.')
    return raw


def bias_prompt(terms):
    if not isinstance(terms, list) or len(terms) > 50:
        raise ValueError("Use at most 50 vocabulary terms.")
    clean = []
    for term in terms:
        if not isinstance(term, str) or not 1 <= len(term) <= 100:
            raise ValueError("Invalid vocabulary term.")
        if any(ord(c) < 32 or c in "\u2028\u2029" for c in term):
            raise ValueError("Vocabulary terms cannot contain line breaks or control characters.")
        term = " ".join(term.split())
        if term and term.casefold() not in [t.casefold() for t in clean]:
            clean.append(term)
    return (" ".join(clean) + "\n" if clean else "") + "Thai"


class Recognizer:
    def __init__(self, model_path):
        import numpy as np
        import torch
        from transformers import AutoModelForMultimodalLM, AutoProcessor
        if not torch.cuda.is_available():
            raise RuntimeError("CUDA is unavailable. Install the NVIDIA driver and the CUDA PyTorch build using Setup models.")
        self.np, self.torch = np, torch
        self.processor = AutoProcessor.from_pretrained(model_path, local_files_only=True)
        self.model = AutoModelForMultimodalLM.from_pretrained(
            model_path, dtype=torch.bfloat16, device_map="cuda", local_files_only=True
        ).eval()
        self.gpu = torch.cuda.get_device_name(0)

    def transcribe(self, pcm, terms):
        prompt = bias_prompt(terms)
        raw = decode_pcm(pcm)
        audio = self.np.frombuffer(raw, dtype="<i2").astype(self.np.float32) / 32768.0
        # Avoid hallucinated transcripts on digital silence / effectively silent clips.
        if float(self.np.sqrt(self.np.mean(audio ** 2))) < 0.0003:
            return ""
        return self._decode_audio(audio, prompt, depth=0)

    def _decode_audio(self, audio, prompt, depth):
        if float(self.np.sqrt(self.np.mean(audio ** 2))) < 0.0003:
            return ""
        messages = [
            {"role": "system", "content": [{"type": "text", "text": prompt}]},
            {"role": "user", "content": [{"type": "audio", "audio": audio}]},
        ]
        inputs = self.processor.apply_chat_template(
            [messages], tokenize=True, add_generation_prompt=True,
            return_dict=True, return_tensors="pt"
        ).to(self.model.device)
        # Audio features arrive as float32; CUDA convolution weights are BF16.
        # Keep integer token/mask tensors intact while matching floating features.
        for key, value in inputs.items():
            if self.torch.is_tensor(value) and value.is_floating_point():
                inputs[key] = value.to(dtype=self.model.dtype)
        budget = min(768, max(96, int(len(audio) / 16000 * 24)))
        with self.torch.inference_mode():
            output = self.model.generate(**inputs, max_new_tokens=budget, do_sample=False)
        tokens = output[:, inputs["input_ids"].shape[1]:]
        # A length-limited result must not be mistaken for a complete transcript.
        if tokens.shape[1] >= budget:
            del inputs, output, tokens
            # Small ASR models can repeat on a language switch. Retry contiguous
            # shorter pieces near quiet boundaries instead of accepting a loop.
            if depth < 3 and len(audio) > 3 * 16000:
                middle = len(audio) // 2
                candidates = range(max(16000, middle - 16000), min(len(audio) - 16000, middle + 16000), 800)
                split = min(candidates, key=lambda i: float(self.np.mean(audio[i - 400:i + 400] ** 2)))
                return " ".join(filter(None, [self._decode_audio(audio[:split], prompt, depth + 1),
                                              self._decode_audio(audio[split:], prompt, depth + 1)]))
            raise RuntimeError("A speech segment could not be transcribed completely. Audio has been retained for retry; consider a shorter dictation.")
        result = self.processor.decode(tokens, return_format="transcription_only")[0].strip()
        del inputs, output, tokens, audio
        return result


class EnglishRecognizer:
    def __init__(self, model_path):
        import numpy as np
        import torch
        from transformers import WhisperForConditionalGeneration, WhisperProcessor
        if not torch.cuda.is_available():
            raise RuntimeError('CUDA is unavailable. Use Setup models to install the CUDA runtime.')
        self.np, self.torch = np, torch
        self.processor = WhisperProcessor.from_pretrained(model_path, local_files_only=True)
        self.model = WhisperForConditionalGeneration.from_pretrained(
            model_path, dtype=torch.float16, device_map='cuda', local_files_only=True
        ).eval()
        self.gpu = torch.cuda.get_device_name(0)

    def transcribe(self, pcm, terms):
        raw = decode_pcm(pcm)
        audio = self.np.frombuffer(raw, dtype='<i2').astype(self.np.float32) / 32768.0
        if float(self.np.sqrt(self.np.mean(audio ** 2))) < 0.0003:
            return ''
        features = self.processor(audio, sampling_rate=16000, return_tensors='pt', return_attention_mask=True)
        inputs = {'input_features': features.input_features.to(device=self.model.device, dtype=self.model.dtype),
                  'attention_mask': features.attention_mask.to(self.model.device)}
        # English-only checkpoint: no detection, translation, cleanup model, or
        # vocabulary prefill. This keeps the English path short and predictable.
        with self.torch.inference_mode():
            output = self.model.generate(**inputs, max_new_tokens=384, do_sample=False,
                                         return_timestamps=False, return_dict_in_generate=True).sequences
        if int(output[0, -1]) != self.model.generation_config.eos_token_id:
            raise RuntimeError('English transcription reached its output limit. Use a shorter recording.')
        return self.processor.batch_decode(output, skip_special_tokens=True)[0].strip()


def emit(value):
    print(json.dumps(value, ensure_ascii=False), flush=True)


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="strict")
    sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
    os.environ["DO_NOT_TRACK"] = "1"
    model_path = sys.argv[1] if len(sys.argv) > 1 else str(Path(__file__).parent.parent / "models" / "typhoon-ctx")
    english_path = sys.argv[2] if len(sys.argv) > 2 else str(Path(model_path).parent / 'whisper-base-en')
    recognizers = {}
    emit({"protocol": 1, "worker": "medscribe-asr", "modes": ['th', 'en']})
    while True:
        line = sys.stdin.buffer.readline(1200000)
        if not line:
            break
        try:
            if not line.endswith(b"\n"):
                raise ValueError("Request is too large or incomplete.")
            request = json.loads(line)
            operation = request.get("op")
            with contextlib.redirect_stdout(sys.stderr):
                if operation == "load":
                    mode = language_mode(request.get('mode', 'th'))
                    if mode not in recognizers:
                        recognizers[mode] = Recognizer(model_path) if mode == 'th' else EnglishRecognizer(english_path)
                    response = {'ready': True, 'gpu': recognizers[mode].gpu,
                                'model': MODEL_ID if mode == 'th' else ENGLISH_MODEL_ID, 'mode': mode}
                elif operation == "transcribe":
                    mode = language_mode(request.get('mode', 'th'))
                    if mode not in recognizers:
                        raise RuntimeError('Load the ' + mode + ' speech model first.')
                    response = {'text': recognizers[mode].transcribe(request.get('pcm'), request.get('terms', [])), 'mode': mode}
                elif operation == "quit":
                    break
                else:
                    raise ValueError("Unsupported operation.")
            emit(response)
        except Exception as error:
            # Do not include audio, vocabulary, or transcripts in diagnostic logs.
            emit({"error": str(error)[:600]})
            if 'line' in locals() and not line.endswith(b"\n"):
                break


if __name__ == "__main__":
    main()
