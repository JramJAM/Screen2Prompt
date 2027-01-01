# Screen to Prompt

All real user screenshots, including Discord screenshots, are private. Never use them in the repository, documentation, fixtures, examples, issue reports, tests, or development verification, even cropped, blurred, or redacted. Use entirely fictional data and isolated profiles. Review every image and all outgoing files before a push. Never commit browser profiles, sign-ins, prompts from user settings, captures, logs, or build output.

Keep the normal handoff user-initiated. On Windows capture only the user-selected screen rectangle. Never reinterpret a legacy window selection as screen coordinates. Verify the fresh ChatGPT destination. Never reuse an existing conversation, overwrite a draft, or retry a send. Keep automated tests offline.

Keep portable behavior and tests in src/Core and tests/Core. Use PowerShell 7 with scripts/verify.ps1 for Windows and Bash with scripts/verify-linux.sh on Linux or WSL 2. Linux sending requires an explicit Select area and send action and a verified new browser chat. Respect portal consent and cropping. Keep Open PNG and --capture manual. Keep hosted jobs public-only on free standard runners. Release tags require an explicit user request.
