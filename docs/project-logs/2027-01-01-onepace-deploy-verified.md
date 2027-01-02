# One Pace real-tvdbid search fix — deploy & verification (2027-01-01)

Companion to `2027-01-01-prowlarr-onepace-real-tvdbid-search-deploy.md` (the plan). This records the actual deploy and live proof for commit `62336842f` (`fix(onepace): honour season/episode tokens for real tvdbid searches`).

## Build & ship

- Tests before build: full `Prowlarr.Core.Test` suite **620 passed / 0 failed / 6 skipped**; OnePace-filtered run **51/51**; new regression test was red before the code change and green after.
- Image built locally with podman: `ghcr.io/wetw0rks-c0ding/prowlarr-oidc:onepace-62336842f` (image id `8409553ecb20`). `podman save` → scp tar to bertha → `docker load` (420 MB tar).
- ghcr push was not possible with the local token (403 checking blob), so the image was shipped via `docker load` on bertha.
- Compose tag swapped `onepace-c5393d2a0` → `onepace-62336842f` in both the main compose file and the override (the override is a symlink to `nodeopts-override.yaml`; Python `open(path,"w")` was used so the symlink is preserved). Backups created: `*.bak-20270101-185632-onepace623`. No port bindings changed (`9696:9696` untouched).
- Serve dance for :9696: `tailscale serve --https=9696 off` → `docker compose up -d prowlarr` → `tailscale serve --bg --https=9696 http://0.0.0.0:9696`. Serve rule restored; container `0.0.0.0:9696->9696/tcp`.
- Container confirmed on image `8409553ecb20`, started `2027-01-01T23:57:13Z`.

## Live verification (script `/tmp/verify_onepace_realtvdbid.sh`, run on bertha)

1. `t=tvsearch&tvdbid=81797&season=16&ep=1` →
   `[One Pace][237-238] Skypiea 01 [1080p][CA5552FC].mkv S16E01` — the originally failing query now returns the release.
2. `tvdbid=81797&season=16` → `S16E01 S16E02 … S16E25` all present.
3. `t=search&query=Skypiea` → `S16E01 … S16E25` (free-text/term-search regression intact).
4. `tvdbid=9000000&season=16&ep=1` → Skypiea 01 (reserved synthetic-series path intact).
5. **End-to-end Sonarr:** interactive release search for monitored One Pace S16E01 (Sonarr episode id `61057`, synthetic series `1102`) returned the One Pace release from indexer **One Pace (Prowlarr)**:
   `[One Pace][237-238] Skypiea 01 [1080p][CA5552FC].mkv S16E01`.
   `approved=False` only because `Existing file meets cutoff: HDTV-720p` (the episode already has a file) — a quality/cutoff decision, not a search/discovery failure.

## Library mapping note

- Real One Piece series `120` (tvdb `81797`) season 16 is the **Punk Hazard** arc and its episodes are unmonitored.
- The monitored **Skypiea** arc lives in the synthetic **One Pace** series `1102` (tvdb `9000000`), season 16 = S16E01–S16E28 (Sonarr episode ids `61057`–`61084`; E01–E25 are the arc cuts, E26 = EP.195, E27/E28 = cut specials).
- The removed `tvdbId != 9000000` short-circuit only affected direct/third-party tvdbid searches; the SxxEyy token filter remains authoritative whenever Season/Episode criteria are present, so both the synthetic series and any real-tvdbid season/episode query resolve to the correct One Pace releases.
