# Third-party components

The root MIT license covers original System Monitor code. It does not relicense
third-party code, libraries, drivers or firmware modules.

- Source files marked `Derived from LibreHardwareMonitor` remain MPL-2.0.
  Their notices must be retained. Upstream:
  https://github.com/LibreHardwareMonitor/LibreHardwareMonitor.
- LibreHardwareMonitorLib 0.9.6 is restored from NuGet under its own license.
- PawnIO modules are LGPL-2.1-or-later, upstream:
  https://github.com/namazso/PawnIO.Modules. The public source export does not
  redistribute precompiled module blobs. `tools/prepare-pawn.ps1` extracts the
  exact modules from the restored LibreHardwareMonitorLib NuGet assembly for
  local builds. See `Hardware/Native/Pawn/Blobs/NOTICE.md`.
- PawnIO driver installation is separate and uses the upstream signed installer:
  https://pawnio.eu. No driver is relicensed as MIT.
- React, uPlot, Vite and TypeScript, and Microsoft NuGet packages retain their
  upstream licenses. Exact package versions are recorded in project files and
  `web/package-lock.json`.
- NVIDIA NVAPI/NVML and AMD/Intel APIs are accessed through installed vendor
  drivers. Vendor driver binaries are not part of the source repository.

For installer distributions the restored dependencies and runtime modules are
separate third-party materials. Keep their notices and license texts with the
distribution. Original derived source is included with its existing headers.

Corresponding upstream source archives are attached to this release: PawnIO.Modules 0.1.6 and LibreHardwareMonitor at commit 3d331e3370efb858411f19511373eff65a218701 (NuGet 0.9.6). All 12 embedded PawnIO module hashes were checked against that upstream commit.
