// Builds data/zones.json from the Albion Data Project world dump (ao-data/ao-bin-dumps).
//
//   node scripts/build-zones.mjs                    # download the latest dump
//   node scripts/build-zones.mjs --input world.json # use a local copy of cluster/world.json
//
// The output is the single source of zone names, colors, tiers, static exits, world map
// positions and the
// fixed contents of each map (quality, gathering resources, dungeons) for both the web
// app and the desktop client (which copies it at build time). Chests are not in the
// dump; players add them on the map (maps table, synced from this file by lib/maps.ts).

import { readFile, writeFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";

const SOURCE_URL = "https://raw.githubusercontent.com/ao-data/ao-bin-dumps/master/cluster/world.json";
const OUTPUT_PATH = fileURLToPath(new URL("../data/zones.json", import.meta.url));

// Zone colors shared with lib/zone-colors.ts and the client's ZoneCatalog.
function colorFor(type) {
  if (type.startsWith("TUNNEL_HIDEOUT")) return "road-hideout";
  if (type.startsWith("TUNNEL")) return "road";
  if (type.startsWith("PLAYERCITY") || type === "STARTINGCITY") return "city";
  if (type.startsWith("OPENPVP_BLACK") || type === "PASSAGE_BLACK") return "black";
  if (type.startsWith("OPENPVP_RED") || type === "PASSAGE_RED") return "red";
  if (type.startsWith("OPENPVP_YELLOW") || type === "PASSAGE_YELLOW") return "yellow";
  if (type === "SAFEAREA" || type === "PASSAGE_SAFEAREA" || type === "STARTAREA") return "blue";
  return "other";
}

function tierFor(file) {
  const match = /_T(\d)_/.exec(file ?? "");
  return match ? Number(match[1]) : undefined;
}

// Roads: the TUNNEL_* type names the map quality. Black zones: OPENPVP_BLACK_1 to _6
// is the Outlands quality level Q1 to Q6 (it matched all 267 zones of the 2021
// DevTrackers season point table that still exist).
function qualityFor(type) {
  const black = /^OPENPVP_BLACK_([1-6])$/.exec(type);
  if (black) return black[1];
  if (!type.startsWith("TUNNEL")) return undefined;
  if (type.startsWith("TUNNEL_HIDEOUT")) return "hideout";
  if (type.startsWith("TUNNEL_ROYAL")) return "royal";
  if (type.startsWith("TUNNEL_DEEP")) return "deep";
  if (type.endsWith("_HIGH")) return "high";
  if (type.endsWith("_MEDIUM")) return "medium";
  if (type.endsWith("_LOW")) return "low";
  return undefined;
}

// Gathering nodes the map spawns: [{ type: "ORE", tier: 6, count: 3 }].
function resourcesFor(cluster) {
  return asArray(cluster.distribution?.resource)
    .map((resource) => ({ type: resource["@name"], tier: Number(resource["@tier"]), count: Number(resource["@count"]) }))
    .filter((resource) => resource.type && resource.tier > 0 && resource.count > 0);
}

// Dungeon entrances drawn on the minimap: { solo: 1, group: 2, elite: 1 }.
const DEN_MARKERS = { dungeon_solo: "solo", dungeon_group: "group", dungeon_elite: "elite" };

function densFor(cluster) {
  const dens = {};
  for (const marker of asArray(cluster.minimapmarkers?.marker)) {
    const key = DEN_MARKERS[marker["@type"]];
    if (key) dens[key] = (dens[key] ?? 0) + 1;
  }
  return Object.keys(dens).length > 0 ? dens : undefined;
}

function asArray(value) {
  if (!value) return [];
  return Array.isArray(value) ? value : [value];
}

async function loadWorld() {
  const inputIndex = process.argv.indexOf("--input");
  if (inputIndex !== -1) {
    const path = process.argv[inputIndex + 1];
    console.log(`Reading ${path}`);
    return JSON.parse(await readFile(path, "utf8"));
  }

  console.log(`Downloading ${SOURCE_URL}`);
  const response = await fetch(SOURCE_URL);
  if (!response.ok) {
    throw new Error(`Download failed: HTTP ${response.status}`);
  }

  return response.json();
}

const world = await loadWorld();
// Developer maps ("CrystalRealmDebug", "1900-DynamicTest") carry real zone types.
const TEST_MAP = /debug|test/i;
const clusters = asArray(world?.world?.clusters?.cluster).filter(
  (cluster) =>
    cluster["@id"] &&
    cluster["@enabled"] !== "false" &&
    !cluster["@type"]?.startsWith("DEBUG") &&
    !TEST_MAP.test(cluster["@id"])
);

const zones = clusters.map((cluster) => {
  const type = cluster["@type"] ?? "";
  const zone = {
    id: cluster["@id"],
    name: cluster["@displayname"]?.trim() || cluster["@id"],
    type,
    color: colorFor(type)
  };

  const tier = tierFor(cluster["@file"]);
  if (tier !== undefined) zone.tier = tier;
  if (type.startsWith("TUNNEL") && type.includes("DEEP")) zone.deep = true;
  return { zone, cluster };
});

const worldZoneIds = new Set(zones.filter(({ zone }) => zone.color !== "other").map(({ zone }) => zone.id));

for (const { zone, cluster } of zones) {
  if (!worldZoneIds.has(zone.id)) continue;

  // Exit targets look like "<exit guid>@<target cluster id>".
  const exits = new Set();
  for (const exit of asArray(cluster.exits?.exit)) {
    const target = exit["@targetid"]?.split("@").at(-1);
    if (target && target !== zone.id && worldZoneIds.has(target)) exits.add(target);
  }

  if (exits.size > 0) zone.exits = [...exits].sort();

  // Position on the in-game world map ("x y", y pointing north). Interiors (banks,
  // halls, smugglers' dens), passages, Brecilien and the Roads have none.
  const position = cluster["@worldmapposition"]?.split(" ").map(Number);
  if (position?.length === 2 && position.every(Number.isFinite)) zone.pos = position;

  const quality = qualityFor(zone.type);
  if (quality) zone.quality = quality;
  const resources = zone.color === "city" ? [] : resourcesFor(cluster);
  if (resources.length > 0) zone.resources = resources;
  const dens = densFor(cluster);
  if (dens) zone.dens = dens;
}

const output = zones.map(({ zone }) => zone).sort((a, b) => a.id.localeCompare(b.id));
const lines = output.map((zone) => `  ${JSON.stringify(zone)}`);
await writeFile(OUTPUT_PATH, `[\n${lines.join(",\n")}\n]\n`);

const roads = output.filter((zone) => zone.color.startsWith("road")).length;
console.log(`Wrote ${output.length} zones (${worldZoneIds.size} world zones, ${roads} roads) to ${OUTPUT_PATH}`);
