# Working on System Monitor

Read README.md, docs/DEVELOPMENT.md and the relevant API/CLI contract first.

- `src/SystemMonitor` is Windows plus shared code; `SystemMonitor.Linux/Central`
  hosts the central API; `SystemMonitor.Server` is the Windows agent.
- `web/src` is the common UI. Finish `npm run build --prefix web` before any
  .NET publication that consumes wwwroot.
- Python CLI and Telegram transport use only the standard library.
- Keep user presets, credentials, live IPs, databases and operator deployment
  notes out of the repository and release artifacts. Defaults have no remotes.
- Preserve MPL headers and third-party notices. Root MIT is not a relicensing
  of third-party code or drivers.
- For automation, use `smctl --json` and respect nonzero exit codes. Begin with
  reads and `--dry-run`; do not use `--yes` without authorization for that change.
- API scopes are separate: read, control, Telegram worker. Never broaden one
  scope as a shortcut. Tokens must not appear in URLs or logs.
- Unit/API tests must mock hardware and network mutations. Do not modify a live
  GPU, source, service or VM merely to test a code change.
- Run relevant .NET, web and Python tests. A successful build is not evidence
  of correct real hardware telemetry or a successful remote action.
