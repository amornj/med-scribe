# Third-party components

Med Scribe is an independent application. It is not affiliated with Typhoon, Qwen, OpenAI, Google, Microsoft, or Ollama.

The native microphone recorder (`windows/AudioRecorder.cs`) is adapted from the user's Local TH-EN project at `projects/local-th-en/windows/AudioRecorder.cs`. The native window and Right Alt interaction follow that project's conventions. Its existing model files and runtime are not modified or included.

Model weights are downloaded separately during setup:

- Typhoon ASR Qwen 0.6B CTX: https://huggingface.co/typhoon-ai/typhoon-asr-qwen-0.6b-ctx — Apache 2.0, derived from Qwen3-ASR 0.6B.
- Whisper base.en: https://huggingface.co/openai/whisper-base.en — Apache 2.0 model distribution; https://github.com/openai/whisper provides the original Whisper implementation under MIT. The app runs the English checkpoint through Transformers.
- MedGemma 2 E4B: https://huggingface.co/google/medgemma-2-E4B-it — Health AI Developer Foundations terms and prohibited use policy. The app uses the official Ollama `medgemma2:e4b` distribution.

Runtime dependencies include PyTorch (BSD-style), Transformers and Accelerate (Apache 2.0), Hugging Face Hub (Apache 2.0), NumPy (BSD), SoundFile (BSD), and Ollama (MIT). Consult each distribution's notices and the model repositories for full terms. NVIDIA CUDA components have their own licenses.

MedGemma is a foundation model for development. This application and its Thai medical transcription/note-generation pipeline have not been clinically validated. Generated notes are drafts that require clinician verification. No automatic clinical decisions or EHR submissions are performed.
