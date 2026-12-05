# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## What is signed

Only `FrameX-Setup.exe` (and its copy `FRAME-X-Setup.exe`) attached to [GitHub Releases](https://github.com/babydepdev/framex/releases) of this repository.
Each signed file is built by the GitHub Actions workflow [`.github/workflows/build.yml`](.github/workflows/build.yml) from the tagged commit in this repository, and signed through SignPath only after a maintainer approves the signing request.
Files built on a developer's own computer are never signed.

## Team roles

| Role | Members |
|---|---|
| Committers and reviewers | [babydepdev](https://github.com/babydepdev) |
| Approvers | [babydepdev](https://github.com/babydepdev) |

All team members use multi-factor authentication for GitHub and SignPath.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

FrameX connects to the network only for these user-initiated features:

| Feature | Destination | What is sent |
|---|---|---|
| Update check (only after the user sets an update source; then at most once a day) | `api.github.com` (the repository the user entered) | A standard HTTPS request for the latest release |
| Downloading PresentMon or NVIDIA Profile Inspector (asks first) | `github.com` (GameTechDev/PresentMon, Orbmu2k/nvidiaProfileInspector) | A standard HTTPS download request |
| Ping / connection test to a FiveM server | The server address the user types; `servers-frontend.fivem.net` to look up a `cfx.re/join` code | The join code; ICMP / TCP test packets |
| DNS speed test | Public DNS resolvers listed in the test | DNS queries for common domain names |
| Joining a saved server | Starts FiveM with a `fivem://connect/` link | Nothing is sent by FrameX itself |

FrameX has no telemetry, analytics or crash reporting. Reports such as the compatibility check, crash bundle or admin report are saved or copied locally; the user decides whether to share them.

## Third-party content

The `atom/` folder contains community tweak scripts and power plans collected from other packs; it is not covered by this repository's MIT license. FrameX embeds the power plans from `atom/PostInstall/5 Advanced/Power Plans` so users can choose them in the Power plan page.
The bundled Inter and Noto Sans Thai fonts are licensed under the SIL Open Font License (see `src/FrameX/Resources/Fonts/*-OFL.txt`).
