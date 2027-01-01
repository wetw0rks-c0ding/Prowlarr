# Skypiea (Skypiea) arc — Sonarr search resolution (2027-01-01)

## Summary

The Skypiea arc (manga chapters 237-303, library season 16, arc episodes Skypiea 01-25)
is published on the One Pace feed and is returned by the patched Prowlarr "One Pace"
indexer. It is reachable from Sonarr only through the reserved synthetic "One Pace"
series (Sonarr id 1102, tvdbId 9000000). Searches scoped to the real "One Piece"
series (tvdbId 81797) return no One Pace releases.

## What was proven (live, this session)

- Live Prowlarr on bertha (image `ghcr.io/wetw0rks-c0ding/prowlarr-oidc:onepace-c5393d2a0`):
  `GET /43/api?t=search&query=Skypiea&limit=300` returned the 25 Skypiea releases
  (`[One Pace][237-238] Skypiea 01 [1080p][CA5552FC].mkv S16E01` … `[One Pace][302-303] Skypiea 25 [1080p][C951349C].mkv S16E25`, plus `[Extended] [Outdated]` duplicates).
- `GET /43/api?t=tvsearch&tvdbid=9000000&season=16&ep=1` returned the Skypiea 01 release;
  `season=16` alone returned all 25 Skypiea releases (S16E01-S16E25).
- `GET /43/api?t=tvsearch&tvdbid=81797&season=16&ep=1` returned no release titles.
- Sonarr (API key from `/mnt/nvme-docker-appdata/appdata/sonarr/config.xml`,
  via `https://bertha.tail4a794.ts.net:8989`):
  series lookup `term=One Pace` → series id 1102, title "One Pace", tvdbId 9000000;
  `GET /api/v3/episode?seriesId=1102` → 522 episodes; season 16 has 28 episodes
  (Skypiea 01-19 with real titles, 20-25 generic, 26-28 cut/specials). Episode
  id 61057 = season 16, ep 1, title `[One Pace][237-238] S16E01 - Skypiea 01 [1080p][CA5552FC].mp4`, monitored = True.

## Root cause

`OnePace.FilterReleases` (src/NzbDrone.Core/Indexers/Definitions/OnePace/OnePace.cs,
~line 340) short-circuits to `Array.Empty<ReleaseInfo>()` when
`tv.TvdbId.HasValue && tv.TvdbId.Value != 9000000`. Existing tests
(OnePaceReviewFixesFixture: `TvdbId = 12345` → `BeEmpty()`) assert this
design decision: the indexer only answers searches for the reserved synthetic
series id 9000000.

## What did NOT work

- Sonarr searches scoped to the real "One Piece" series (tvdbId 81797) get zero
  results from the One Pace indexer, so Skypiea episodes do not appear there.

## Where to act next

- User-side: search Sonarr under the "One Pace" series (id 1102, tvdbId 9000000),
  e.g. season 16 / Skypiea episodes, to see the Skypiea releases/eps.
- Code change (not done, needs decision): remove the early return in
  `OnePace.FilterReleases` so real-tvdbid searches are filtered by the SxxEyy
  title tokens; this would also require rewriting the existing
  wrong-tvdbid tests in OnePaceReviewFixesFixture.
