# Albion Portaler

A shared map of Albion Online's Avalonian Roads. A small desktop client detects the
portals you walk through and sends them to a web app that draws every known
connection as a graph of dots. Inspired by the archived
[portaler-core](https://github.com/mawburn/portaler-core), where every portal had to
be typed in by hand.

```text
Albion Online ──UDP──▶ Albion Portaler Client ──HTTP──▶ Web app (Next.js) ──▶ PostgreSQL
                       detects map changes        stores portals, draws the graph
                       shows where you are
```

| Folder | What it is |
| --- | --- |
| `apps/web` | Next.js 16 app: the graph map (Cytoscape), the API the client posts to, Prisma + PostgreSQL |
| `apps/client` | Windows desktop client: .NET 8, Avalonia, passive capture with SharpPcap/Npcap |
| `apps/client-tests` | xUnit tests for the map scanner and the client ↔ web contract |

## What you get

**Web map.** Each zone is a dot, colored by type (road, hideout road, black, red,
yellow, blue). Each portal is a line colored by size (2 green, 7 blue, 20 gold) and
labeled with its time left. Click a dot to see its portals, click a line to set the
size or time, or remove it. You can add portals by hand and mark a home zone. The map
refreshes every 15 seconds.

**Map search.** *Search maps* in the web header opens `/maps`; in the desktop client,
the *Search maps* button (or `Ctrl+K`) opens the same search in a modal. Each word typed
is a case-insensitive regex and a map shows when its name matches every word, in any
order and not side by side: `ce av` finds Cetitos-Avixnum. The search starts at 3
letters and lists each map with its tier, dungeons, chests and large gathering spots
(`lib/map-search.ts` and `MapSearch.cs` follow the same rules).

**Routes.** From any map, the way to the nearest map that matches what you look for,
through the static exits and the Roads portals still open: a safe zone (blue or yellow
zone, rest, Smuggler's Den, city), a blue, yellow or red zone, a black zone or a Road of
Avalon of some tier and quality, or a map by words of its name. *Shortest* takes the
fewest jumps; *Safest* crosses as few red, black and Roads maps as possible. Portals
known to be too small for the party (1–2, up to 7, up to 20) and portals closing within
10 minutes are not used. A route shows its jumps, the size and time left of each
portal, and how long it stays open (until its first portal closes). *All within N
jumps* lists every match in reach instead of the three nearest.

- On the web map, **Route** in the header opens the panel (or *Route from here* on a
  selected map). The route glows on the map, and *Copy a link to this route* gives a
  link that reopens it.
- In the desktop client, the **Route** card of the Map page starts from the map shown in
  the graph. The next jump is marked in the graph (white line and arrow) and on the
  overlay, which also writes the route in one line; it follows you as you change map.

One engine computes both (`apps/web/lib/route.ts`): the web page runs it in the browser,
the client asks `GET /api/route`. A royal city and its portal town in the Outlands are
not linked (the Realmgate is not a static exit), so a route between the royal continent
and the Outlands needs Roads portals.

**Desktop client.** Shows the map you are in (with its dungeons, chests and large gathering
spots as icons next to the name), the open portals there with their state,
and a graph of the maps you can reach from it (portals and static exits). Right after
you take a portal, a card lets you set its size and the time shown in game.

The map you walked in from glows gold in the graph (nothing glows after a teleport).
Click a map of the graph to center it and look further: its known portals, "????" and
static exits. Back and forward (the arrows above the graph, `Alt+←` / `Alt+→` or the
mouse side buttons) walk that history, *My map* returns to where you are, and changing
map in game does too. While looking around, your own map has a teal ring and the map
centered before a lavender one. The number after a name is the map's known open
portals (the gear button can hide it).

The overlay starts hidden each time the client opens. Press `Ctrl+Shift+O` (or use the
**Overlay** button above the graph) to show the same graph on top of Albion: a
click-through, always-on-top window that never takes the focus and stays out of screen
captures (so the minimap and tooltip readers still see the game). A shortcut shows or
hides it from in game. The gear button next to it sets the
opacity, background, position (presets, or move and resize by hand), the shortcut and
what the overlay shows (tier, quality, slots, time left, the route and each contents icon); these
settings are saved on the PC. Text and dots grow with the overlay, and labels are placed
around their dot so they never overlap. Albion must run windowed or in borderless
fullscreen.

## How map changes are detected

The client copies the packet-capture pipeline from Albion Companion (SharpPcap →
PacketDotNet → Photon/Albion.Network) and keeps only two messages:

| Message | Parameters used |
| --- | --- |
| `ChangeCluster` response | `p0` destination zone id (`TNL-168`, `2305`, …), `p255` request id |
| `Join` response | `p2` character name, `p8` current zone id |

When you walk through an exit or a portal, the game client sends a `ChangeCluster`
request and the server's response echoes its request id in `p255`. City travel,
respawns and other teleports arrive as a `ChangeCluster` response without `p255`, so
they never create a route.

A walk-through touching the Roads (at least one `TUNNEL_*` zone) is stored as an
expiring portal. Walks between black, red, yellow and blue zones, or through a city
gate, are stored as permanent static exits that users can remove. Moves within
cities or into hideouts, islands or dungeons are ignored. The client and server
apply the same rules (`ZoneCatalog.cs` and `lib/zones.ts`).

**Portal tooltips.** Albion encrypts the portal objects in its network traffic, so
their destination, slots and timer cannot be sniffed. Instead, while Albion is the
window in front, `PortalTooltipWatcher` copies the screen pixels around the mouse
every 0.6 s (like a screenshot; the game process is never touched). When a portal
tooltip is open, `PortalTooltipReader` finds its orange slots bar by color and reads
the tooltip with the OCR built into Windows:

- **destination:** the zone name under "Road of Avalon to", matched against the zone list (OCR typos allowed);
- **time to close:** the duration after "Closes in" (the "Free to use" timer is ignored);
- **slots:** the "6/7" on the bar = free slots / size, checked against the bar's filled part.

Readings are sent as one batch 1.5 s after the last one, again when the slots or timer
change, or right away if you leave the map. A walk-through through a portal you hovered
also carries its reading. Portals only read count as "read in game", not as uses. The
reader needs an OCR language (English recommended) in Windows language settings and
can be turned off in Settings.

**Portal timers.** Roads portals live 12 to 24 hours (`tunnelsystem.xml`). Without a
timer from the game, a new portal gets an estimated expiry of first sighting + 24h,
shown as `≤ 21h`. A timer read from the tooltip, or typed by a player after hovering
the portal, is exact (to the minute). The OCR can drop part of a timer ("24m" for
"1h 24m"), so a timer read from a tooltip is only used once two readings agree on it.

**"????" portals.** On arrival in a map the client counts its portals twice: the
encrypted portal objects in the traffic, and the portal icons on the minimap. Both can
be off by one or two, so the lower count is sent, and only one minimap count per visit
(icons scroll in and out of the minimap as you move). The web app shows the portals
it cannot match to an identified one as "????".

## Quick start

Requirements: Node.js 20.9+, pnpm, PostgreSQL, the .NET 8 SDK (or newer, with the
.NET 8 runtime), and [Npcap](https://npcap.com) for the client.

```powershell
pnpm install

# Database: use your own PostgreSQL, or `docker compose up -d`.
Copy-Item apps/web/.env.example apps/web/.env   # then edit DATABASE_URL
pnpm db:migrate

pnpm dev:web      # http://localhost:3100
pnpm dev:client   # desktop client
```

In VS Code, **Ctrl+Shift+B** runs the *Start web + client* task: it starts the web app,
waits until it is ready, then opens the client.

In the client, open **Settings** and check the web app URL (default
`http://localhost:3100`). The Map Scanner listens on all network adapters,
then picks up your location at the next map change.

### Configuration

| Where | Setting | Purpose |
| --- | --- | --- |
| `apps/web/.env` | `DATABASE_URL` | PostgreSQL connection |
| `apps/web/.env` | `PORTALER_ACCESS_KEY` | Optional shared key. The web map asks for it once; clients send it as their access key |
| Client settings | Web app URL, access key, start on launch, share character name, debug capture | Stored in `%LOCALAPPDATA%\Albion Portaler Client\settings.json` |

## Data model

Two tables (`apps/web/prisma/schema.prisma`):

| Table | One row per | Notes |
| --- | --- | --- |
| `maps` | world map (roads, open world, cities), keyed by cluster id (`TNL-168`, `3004`) | Name, type, color, exits, tier, quality, resources and dens follow `data/zones.json`; the web app syncs them on start. A black zone's quality (Q1 to Q6) is the number of its `OPENPVP_BLACK_*` type (migration `20261109000000_black_zone_quality`); black passages have none. Chests and large gathering spots of the Roads come from [albionmaps.com.br](https://www.albionmaps.com.br/maps) (migration `20261108000000_albionmaps_roads`). Players can correct any of it; `edited_fields` keeps their changes safe from the sync. A map known only by name has the id `@NAME@<name>` and gets its real id (connections included) once the game data lists it. |
| `connections` | Roads portal or static exit between two maps | Stored as a sorted pair (`map_a_id < map_b_id`). `kind` is `portal` (closes at `expires_at`) or `exit` (no expiry). A portal counted in a map but not identified yet ("????") has `map_b_id` null; it gets its destination when the portal is hovered or walked through. |

## API

All routes except `health` need the access key when one is set
(`Authorization: Bearer <key>` or the web login cookie).

| Method | Route | Body / query |
| --- | --- | --- |
| `GET` | `/api/health` | Web app and database status |
| `GET` | `/api/maps` | Every map, with the players' corrections |
| `PATCH` | `/api/maps/:id` | `{ tier?, quality?, resources?, dens?, chests? }` (null resets to the game data) |
| `GET` | `/api/connections` | Open portals and static exits; `?zone=TNL-168` for one map, `?kind=portal` or `?kind=exit` for one kind |
| `GET` | `/api/route` | `?from=TNL-168` and a goal: `kinds` (`blue`, `yellow`, `red`, `black`, `road`, `rest`, `smuggler`, `city`), `tierMin`, `tierMax`, `qualities`, `name`, `zone`. Options: `prefer=safest`, `party` (2, 7 or 20), `minLeft` (minutes), `limit`, `maxHops` |
| `POST` | `/api/connections` | `{ zoneA, zoneB, size, timeLeftMinutes }` added by hand |
| `PATCH` | `/api/connections/:id` | `{ size?: 2 \| 7 \| 20 \| null, timeLeftMinutes? }` |
| `DELETE` | `/api/connections/:id` | |
| `POST` | `/api/client/map-change` | `{ fromZoneId, toZoneId, observedAt, character?, size?, expiresAt? }` walk-through from the client |
| `POST` | `/api/client/portals` | `{ zoneId, observedAt, character?, portals: [{ toZoneId, size?, expiresAt? }] }` portals detected on entering a map |
| `POST` | `/api/client/minimap-scan` | `{ zoneId, observedAt, character?, portals: [{ size? }] }` portals counted in a map; the unidentified ones become "????" |
| `DELETE` | `/api/unknown-portals/:id` | Removes a "????" portal |

## Development

```powershell
pnpm typecheck      # web
pnpm test:web       # route engine
pnpm build:web
pnpm test:client    # scanner, tracker, zone rules, time parsing

# Opt-in checks against a running web app (creates and deletes test portals):
$env:PORTALER_API_URL = "http://localhost:3100"; pnpm test:client
```

- **Replay a capture.** Turn on *Write map packets to debug files* in the client,
  play for a while, then run
  `dotnet run --project apps/client/AlbionPortaler.Client.csproj -- --replay <raw-packets.jsonl>`.
  `CaptureReplayTests` replays the same file when `PORTALER_REPLAY_FILE` points at it.
  Captures contain player data: keep them out of git (`apps/client-tests/Fixtures/local/`
  is ignored).
- **Zone data.** `pnpm zones:update` regenerates `apps/web/data/zones.json` from the
  [Albion Data Project dumps](https://github.com/ao-data/ao-bin-dumps). The client
  copies the same file at build time; the web app updates the `maps` table from it
  when it starts (contents a player edited are kept).
- **After a game patch.** See [apps/client/vendor/README.md](apps/client/vendor/README.md).

## Safety

Passive network capture only: no memory reading, no game file changes, no injection,
no automation. Only portal connections between Roads zones (and, optionally, your
character name) leave your computer.

## Credits

- [portaler-core](https://github.com/mawburn/portaler-core) (AGPL-3.0) for the idea and
  the portal model. No code was copied.
- [ao-data/ao-bin-dumps](https://github.com/ao-data/ao-bin-dumps) for zone names, types,
  tiers and exits.
- [albionmaps.com.br](https://www.albionmaps.com.br/) (by Tifane and Voggoratth) for their
  census of the Roads maps: chests and large gathering spots of every map.
- The chest, resource and dungeon icons in `apps/client/Assets/MapIcons` are Albion Online
  game art (Sandbox Interactive).
- Packet parsing libraries listed in [apps/client/vendor/README.md](apps/client/vendor/README.md).
