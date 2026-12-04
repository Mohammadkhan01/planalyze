# Demo video tooling

Scripts used to record the FarmOps walkthrough videos. They are rough and tied to the machine they were made on, so treat them as a starting point.

- `demo.mjs` records the English walkthrough and `demo-bn.mjs` the Bangla one. Both drive Chrome with puppeteer-core, add captions and a fake cursor, and log when each sentence starts.
- `narr.json` and `bn.json` hold the narration text (and the Bangla captions). Audio clips are made with `edge-tts`, for example `edge-tts --voice bn-IN-TanishaaNeural --text "..." --write-media 00.mp3`, then mixed over the screen recording with ffmpeg at the logged times.
- `reset-api.sh` restarts the API on a fresh seeded SQLite database with a raised auth rate limit.

Assumptions to change for your machine: the scripts read and write under `/tmp/pp`, expect Chrome at `/usr/local/bin/google-chrome`, an API on `localhost:5187` and the web app on `localhost:4281`, and (for recording) a screen of 1920x1200. Run `npm install` first.

Demo logins: `demo@farmops.local` (Owner) and `worker@farmops.local` (Worker), password `Demo-pass-123`.
