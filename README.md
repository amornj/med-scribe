# Med Scribe for Windows

A native Windows app for Thai healthcare professionals. Hold **Right Alt** for Thai mixed with English medical terms, or **Right Ctrl** for English dictation. Speak and release to transcribe. Or select **Speech language** and click **Record** to capture a longer doctor–patient conversation. Review the transcript and create a **visit note**, **consultation note**, **admission note**, **SOAP** note, **referral letter**, or **pharmacist letter**.

**V1 keeps all model weights and the GPU runtime separate from the Windows app.** They run locally on the PC's NVIDIA GPU and are never bundled in the app download or committed to Git. Repository: [amornj/med-scribe](https://github.com/amornj/med-scribe).

The design follows Local TH-EN's native window, tray, and global hold-to-record interaction. This is a separate app and does not change Local TH-EN.

## Build and start

Windows 10/11 x64 with .NET Framework 4.8. No .NET SDK or Node.js required.

```powershell
.\scripts\Build.ps1 -Test
.\dist\MedScribe-Windows-x64\MedScribe.exe
```

You can also double-click **Build Med Scribe.cmd** and **Start Med Scribe.cmd**. The launcher chooses the highest-version built executable under `dist/`. The default build is in `dist/MedScribe-Windows-x64/`. Keep each app folder together.

To build an update alongside a running version, use `scripts/Build.ps1 -Test -OutputDirectory dist/MedScribe-v0.3.0-Windows-x64`. Save the open encounter and quit the old app before launching the updated executable; Med Scribe allows one running instance.

`scripts/Package-App.ps1` creates a small **app-only ZIP** using an explicit file allowlist. It excludes weights, Python runtime, local machine paths, and encounter data. Configure the separate local GPU runtime in **Models & settings** after extracting it.
Pass `-AppDirectory dist/MedScribe-v0.3.0-Windows-x64` to package a build from that alternate location. The ZIP filename follows the executable's version.

## Prepare the local models

Setup needs internet, Python 3.14 x64, a recent NVIDIA driver, an NVIDIA CUDA GPU, and a recent [Ollama for Windows](https://ollama.com/download/windows). This build targets a 16 GB GPU such as the RTX 5070 Ti. Allow roughly 15–25 GB of disk space for the runtime, model files, and downloads. Close GPU-heavy apps if memory is tight.

Open **Models & settings** to choose the Python runtime, Ollama executable, and local model folder. Use **Setup models** if the models are not already installed, then **Save & load models**. A source build writes an ignored `local-models.json` beside the app pointing to `.venv/` and `models/` in the project root. Those folders remain separate from the Windows build. Alternatively:

```powershell
.\dist\MedScribe-Windows-x64\scripts\Setup-Models.ps1
```

The models are:

1. [Typhoon ASR Qwen 0.6B CTX](https://huggingface.co/typhoon-ai/typhoon-asr-qwen-0.6b-ctx), using CUDA PyTorch and Transformers. Vocabulary uses the model's strict space-joined hints followed by `Thai` on a new line. Setup records the downloaded model revision.
2. The newly released [MedGemma 2 E4B](https://ollama.com/library/medgemma2), using the exact official `medgemma2:e4b` Ollama model, quantized for desktop use. The app starts a private loopback service at `127.0.0.1:18465`, with separate weights in the configured model folder's `ollama/` directory. It does not change the normal Ollama service on port 11434. All layers are requested on GPU. The note model unloads after each generation.
3. [Whisper base.en](https://huggingface.co/openai/whisper-base.en), the 74M parameter English-only checkpoint, using the existing CUDA PyTorch/Transformers runtime in FP16. English dictation goes directly from audio to text without language detection, dictionary prefill, or a text cleanup model. Whisper weights are stored separately in `whisper-base-en/`. Typhoon and Whisper stay loaded between recordings to avoid repeated startup delays. Either speech engine can work when the other is unavailable; the app never silently switches a recording to another engine.

After setup, inference is local. There is no cloud speech or note API. The speech worker runs offline over private process pipes. The app only contacts its local note service. Setup and explicit model downloads require internet. This is a local installation; the Python environment depends on the installed Python interpreter. For another PC, copy the lightweight app and configure that PC's separate runtime/models. Without `local-models.json`, default model/runtime locations are under `%LOCALAPPDATA%/MedScribe/`. You can select existing local paths in Settings. This first version does not produce a bundled offline installer.

## Use

1. Choose the specialty, **Clinical dictation** or **Doctor–patient conversation**, note format, and note language. An encounter reference is optional.
2. Hold **Right Alt** anywhere in Windows for Thai + medical English (Typhoon), or **Right Ctrl** for English (Whisper), then release to transcribe. Each shortcut selects its speech engine regardless of the current selector. The keys are reserved while enabled and their models are ready; pause both from the tray or Settings when needed. For hands-free capture or WAV import, choose **Speech language** first. Click **Record** / **Stop recording** to capture. Closing the window keeps the app in the tray; recording remains visible in the tray tooltip. If both shortcuts overlap, the first one owns the recording until it is released.
3. Recordings append to the same transcript. The maximum is 30 minutes per recording. Audio is transcribed after stopping, in contiguous chunks of up to 25 seconds, with boundaries selected near quiet intervals. It is not a real-time/streaming recognizer. Chunk boundaries can affect words; review the source. WAV import accepts **16 kHz mono PCM16** only.
4. Correct the editable source, then select **Create note**. Thai prose with English medical terms is the default; English output is also available. The model is instructed to use only stated facts and mark missing sections as undocumented. Speaker identities are **not** detected; use explicit speaker labels if attribution matters.
5. Edit and verify the draft. **Reviewed** records your review status. Changing the source or note options marks the existing note outdated. Incomplete or canceled output stays labeled incomplete. Copy/export includes the draft/review state. Export does not send anything to an EHR.
6. **Save encounter** explicitly writes the transcript, note, reference, source snapshot, and note options to a `.medscribe.json` file. **Open** restores it. **New encounter** and **Quit** prompt to save unsaved text. Use the tray's **Quit Med Scribe** to fully stop the app and its private workers.

If transcription fails or is canceled, completed chunks stay in the transcript and unprocessed audio stays in memory for **Retry audio**. **Discard audio** clears the remainder. Windows lock/suspend stops recording and retains the audio for retry. No automatic text insertion into another app is performed; use Copy and paste.

## Letters for continuing care

Choose either letter in **Note format**, dictate or type its source details, then select **Create note**. Both formats support Thai with medical English and English, editing, copy/text export, and saving/reopening an encounter.

- **Referral letter**: addressed to the receiving clinician/facility, with the patient identification, explicit reason for referral, clinical course, relevant findings/investigations, current prescribed medicines and allergies, pending results, requested continuing care, follow-up arrangements, and referring clinician/contact details.
- **Pharmacist letter**: addressed to the pharmacist/pharmacy, documenting an explicit clinician request to supply previously prescribed medicines until the next follow-up. Dictate the existing prescription reference, medicine name/strength/dose/route/frequency, any explicitly prescribed quantity and duration/stop date, allergies, next follow-up date, and prescriber/contact details. Medication directions are requested as a verbatim quote, including when the surrounding letter is in English, to avoid rewriting or confusing a dose with the supply quantity. The model is instructed to distinguish medication history from an actual supply request and avoid calculating quantities or extending treatment.

Missing details are marked undocumented and listed for clarification. Both letters leave a signature section for the clinician to complete. They remain drafts for review; the app does not sign or send them, and the pharmacist letter is not presented as a replacement prescription.

## Medical vocabulary

Built-in spelling lists cover general medicine and eight specialties. **Medical dictionary** adds personal preferred spellings, including abbreviations and names. Each term can apply to all specialties or one specialty, and can be enabled/disabled. Import/export uses UTF-8 text, one preferred spelling per line (specialty and enabled state are stored in the app, not in the text export).

For **Typhoon Thai dictation**, enabled personal entries have first priority, followed by specialty and common vocabulary, up to **50 hints per recording**. If more than 50 personal terms are active, the first 50 are used. Keep a focused dictionary for the selected specialty. Hints guide recognition; they do not perform automatic find-and-replace on clinical text. Whisper English dictation does not use dictionary hints.

## Data and limits

- Audio and encounter text stay in memory by default; there is no automatic recording or transcript history. Closing to tray retains the encounter in memory. Quitting clears it.
- Preferences and the personal dictionary are stored in `%LOCALAPPDATA%/MedScribe/`. Dictionary entries may contain sensitive names; add only what you intend to keep.
- Explicit encounter/text exports are ordinary **unencrypted local files**. Use your organization's approved storage and retention procedures.
- Speech and note services do not persist transcripts to logs. The system clipboard can retain copied text under your Windows clipboard settings.
- Notes accept at most 28,000 source characters. Larger transcripts must be split; the app never silently truncates the source. Note generation is bounded and cancellation is available.
- This is a development build, **not clinically validated**. Verify names, numbers, negations, medications, allergies, and every generated note before use. Model prompting cannot guarantee factual accuracy.
- Synthetic mixed-language testing showed that Typhoon can omit English phrases or render medical terms in Thai script despite hints. Repetition-limit failures retry shorter contiguous audio segments. This improves completion but does not establish transcription accuracy; always compare the source with what was spoken.

## Verification

`scripts/Build.ps1 -Test` compiles the Windows app and runs native/Python tests for both hold-key states and overlap, vocabulary limits and priority, note-source isolation, source limits, WAV validation, chunk continuity, encounter round trips, strict ASR bias formatting, and worker error recovery. Real GPU smoke tests can be run after setup with `scripts/Test-Models.ps1 -WavFile PATH_TO_SYNTHETIC_WAV` while the app's private note service is running. Pass `-SpeechLanguage en` for Whisper, and `-AppDirectory` for an alternate build folder. The fixture must be synthetic 16 kHz mono PCM16 audio under 25 seconds. The tests exercise real ASR, repeated requests, silence, error recovery, six document formats, missing pharmacist-letter details, and cancellation. Microphone and physical Right Alt / Right Ctrl use should also be checked on the target PC.

To test both speech engines through the app's actual C# speech service without opening or modifying an encounter, run `scripts/Test-Speech.ps1 -ThaiWav SYNTHETIC_THAI_WAV -EnglishWav SYNTHETIC_ENGLISH_MEDICAL_WAV -AppDirectory dist/MedScribe-v0.3.0-Windows-x64`. This checks engine switching, missing-model isolation, no fallback, silence, and recovery from malformed audio. Use a Thai greeting and an English sample containing “chest pain”; these are synthetic test fixtures, not patient recordings.

On an RTX 5070 Ti, one 12.55-second synthetic English medical recording took 0.76 seconds on its first Whisper request and 0.20–0.21 seconds on two repeated requests; cold worker/model loading took 7.2 seconds. The same sample took 0.45 seconds through the app service with both speech engines loaded. These are local timing observations, not an accuracy evaluation. The model recognized “blood pressure 120 over 80” but wrote “met form in” for “metformin”; review medication names and numbers.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for model and runtime terms.
