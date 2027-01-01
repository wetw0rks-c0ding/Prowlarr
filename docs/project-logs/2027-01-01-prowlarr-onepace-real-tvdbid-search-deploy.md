# Prowlarr One Pace real-tvdbid search fix — deploy runbook (2027-01-01)

## Summary

Skypiea (One Piece arc part 16) releases are indexed by the patched "One Pace" indexer, but they do not
surface in searches scoped to the real "One Piece" series (tvdbId 81797) because
`OnePace.FilterReleases` short-circuited any `TvSearchCriteria` whose `TvdbId` was not the reserved
9000000. This runbook covers the code fix (remove the gate so SxxEyy token filters apply) and the image
rebuild/redeploy on bertha.

## Root cause (verified live)

- Live Prowlarr (bertha, image `ghcr.io/wetw0rks-c0ding/prowlarr-oidc:onepace-c5393d2a0`):
  `t=search&query=Skypiea` → Skypiea releases; `t=tvsearch&tvdbid=9000000&season=16&ep=1` →
  Skypiea 01 release (`[One Pace][237-238] Skypiea 01 [1080p][CA5552FC].mkv S16E01`).
- `t=tvsearch&tvdbid=81797&season=16&ep=1` → no releases (the gate).
- Code: `src/NzbDrone.Core/Indexers/Definitions/OnePace/OnePace.cs`, `FilterReleases(IList<ReleaseInfo>, SearchCriteriaBase)`,
  block `if (tv.TvdbId.HasValue && tv.TvdbId.Value != 9000000) return Array.Empty<ReleaseInfo>();` (~line 340).
- Sonarr: real One Piece series (id 120, tvdbId 81797) has seasons 0-23, zero episodes; the synthetic
  "One Pace" series (id 1102, tvdbId 9000000) has the episodes including season 16 (Skypiea 01-25).

## Code change (by subagent builder, TDD)

- Remove the early `Array.Empty` return so real-tvdbid `TvSearchCriteria` fall through to the existing
  season/episode title-token filters (S16E01...).
- Update the wrong-tvdbid tests in `src/NzbDrone.Core.Test/IndexerTests/OnePaceTests/OnePaceReviewFixesFixture.cs`
  (TvdbId = 12345 cases) and add a regression test: `TvdbId = 81797, Season = 16, Episode = "1"` returns the
  Skypiea 01 release; `TvdbId = 12345, Season = 35, Episode = "62"` returns the Wano 62 release.
- Known test invocation (pre-existing NU1903/StyleCop failures otherwise):
  `dotnet test src/NzbDrone.Core.Test/Prowlarr.Core.Test.csproj -p:NuGetAudit=false -p:RunAnalyzers=false --filter "FullyQualifiedName~OnePace"`

## Build

Repo: /home/missioncontrol/Nextcloud/vibe-codez/Prowlarr (branch feature/onepace-indexer).
Build from the repo root (Dockerfile builds frontend + self-contained .NET backend):

```
docker build -t ghcr.io/wetw0rks-c0coding/prowlarr-oidc:<tag> .
```

Tag convention from history: `onepace-<short-commit>` (e.g. `onepace-c5393d2a0`).

## Image swap (bertha)

Current compose: /mnt/nvme-docker-appdata/appdata/prowlarr/docker-compose.yml (on bertha).
Swap the image line with the helper (creates a timestamped backup):

```
python3 /tmp/opencode/edit_image.py /mnt/nvme-docker-appdata/appdata/prowlarr/docker-compose.yml \
  "ghcr.io/wetw0rks-c0ding/prowlarr-oidc:onepace-c5393d2a0" "ghcr.io/wetw0rks-c0ding/prowlarr-oidc:<tag>"
```

## Redeploy (bertha)

```
ssh -o BatchMode=yes -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null root@192.168.4.127 \
  "cd /mnt/nvme-docker-appdata/appdata/prowlarr && docker compose up -d prowlarr"
```

Wait for the container to be healthy, then verify (Prowlarr API key via
`docker exec prowlarr grep -o "<ApiKey>[^<]*" /config/config.xml | sed "s/<ApiKey>//"`).

## Live verification

- `GET /43/api?t=tvsearch&tvdbid=81797&season=16&ep=1&apikey=$K` must return the Skypiea 01 release
  (`... Skypiea 01 ... S16E01`).
- `GET /43/api?t=tvsearch&tvdbid=81797&season=16&apikey=$K` must return the 25 Skypiea releases
  (S16E01-S16E25).
- `GET /43/api?t=search&query=Skypiea&limit=300` still returns Skypiea releases (no regression).
- Sonarr: the real One Piece series (id 120) should now match One Pace releases via the tvdbid; the
  "One Pace" series (id 1102) must keep working.
- Run the OnePace test suite after rebuild (same test command above).

## Files touched by this task

- src/NzbDrone.Core/Indexers/Definitions/OnePace/OnePace.cs
- src/NzbDrone.Core.Test/IndexerTests/OnePaceTests/OnePaceReviewFixesFixture.cs (and possibly a new fixture)
- docs/project-logs/2027-01-01-onepace-skypiea-sonarr-search.md (investigation)
