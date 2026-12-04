"""Online setup only. The application worker itself is always offline."""
import json
import os
from pathlib import Path
import sys


def main():
    root = Path(sys.argv[1]).resolve()
    os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
    os.environ["HF_HOME"] = str(root / ".download-cache")
    import torch
    from huggingface_hub import model_info, snapshot_download
    if not torch.cuda.is_available():
        raise RuntimeError("NVIDIA CUDA is unavailable. Install/update the NVIDIA driver before setting up Typhoon.")
    print("GPU:", torch.cuda.get_device_name(0), flush=True)
    model_id = "typhoon-ai/typhoon-asr-qwen-0.6b-ctx"
    revision = model_info(model_id).sha
    target = root / "typhoon-ctx"
    snapshot_download(model_id, revision=revision, local_dir=target,
                      ignore_patterns=["*.md", "*.png", "*.jpg", ".gitattributes"], max_workers=3)
    (target / "medscribe-source.json").write_text(
        json.dumps({"repository": model_id, "revision": revision}, indent=2), encoding="utf-8")
    print("Typhoon CTX ready:", revision, flush=True)


if __name__ == "__main__":
    main()
