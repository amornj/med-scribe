"""Online setup only. The application worker itself is always offline."""
import json
import os
from pathlib import Path
import sys
import argparse


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('model_directory', type=Path)
    parser.add_argument('--only', choices=['all', 'thai', 'english'], default='all')
    args = parser.parse_args()
    root = args.model_directory.resolve()
    os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
    os.environ["HF_HOME"] = str(root / ".download-cache")
    import torch
    from huggingface_hub import model_info, snapshot_download
    if not torch.cuda.is_available():
        raise RuntimeError("NVIDIA CUDA is unavailable. Install/update the NVIDIA driver before setting up Typhoon.")
    print("GPU:", torch.cuda.get_device_name(0), flush=True)
    models = []
    if args.only in ('all', 'thai'):
        models.append(('typhoon-ai/typhoon-asr-qwen-0.6b-ctx', 'typhoon-ctx'))
    if args.only in ('all', 'english'):
        models.append(('openai/whisper-base.en', 'whisper-base-en'))
    for model_id, directory in models:
        revision = model_info(model_id).sha
        target = root / directory
        snapshot_download(model_id, revision=revision, local_dir=target,
                          allow_patterns=['*.json', '*.txt', '*.safetensors', '*.model'],
                          max_workers=3)
        (target / 'medscribe-source.json').write_text(
            json.dumps({'repository': model_id, 'revision': revision}, indent=2), encoding='utf-8')
        print(model_id, 'ready:', revision, flush=True)


if __name__ == "__main__":
    main()
