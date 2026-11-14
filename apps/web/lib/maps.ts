import { Prisma, type Map as MapRow } from "@prisma/client";
import { prisma } from "./db";
import { CONTENT_FIELDS, NAME_ONLY_PREFIX, type ContentField, type Zone, type ZoneColor, type ZoneContents } from "./zone-colors";
import { getZone, isStaticExit, zones } from "./zones";

export type MapChanges = { [K in ContentField]?: ZoneContents[K] | null };

// Contents data/zones.json provides; chests and gathering spots come from
// albionmaps.com.br (migration 20261108000000_albionmaps_roads) and players.
const GAME_FIELDS = ["tier", "quality", "resources", "dens"] as const satisfies readonly ContentField[];

// Compares JSON values regardless of key order (Postgres JSONB reorders keys).
function sameValue(first: unknown, second: unknown): boolean {
  const canonical = (value: unknown): unknown =>
    value !== null && typeof value === "object" && !Array.isArray(value)
      ? Object.fromEntries(Object.entries(value).sort(([a], [b]) => a.localeCompare(b)).map(([k, v]) => [k, canonical(v)]))
      : Array.isArray(value)
        ? value.map(canonical)
        : value;
  return JSON.stringify(canonical(first ?? null)) === JSON.stringify(canonical(second ?? null));
}

const json = (value: unknown) => (value === null || value === undefined ? Prisma.DbNull : (value as Prisma.InputJsonValue));
const nameKey = (name: string) => name.toLowerCase().replace(/[^a-z]/g, "");

function gameColumns(zone: Zone) {
  return {
    name: zone.name,
    type: zone.type,
    color: zone.color,
    deep: zone.deep ?? false,
    exits: zone.exits ?? [],
    worldX: zone.pos?.[0] ?? null,
    worldY: zone.pos?.[1] ?? null
  };
}

// Every static exit of the game data as an "exit" connection, so the open world is on
// the map before anyone walks it (migration 20261110000000_world_static_exits did the
// first ones). Exits already stored keep their row.
async function syncGameExits(): Promise<void> {
  const pairs = new Map<string, { mapAId: string; mapBId: string }>();
  for (const zone of zones) {
    for (const exitId of zone.exits ?? []) {
      if (!isStaticExit(zone.id, exitId)) continue;
      const [mapAId, mapBId] = zone.id < exitId ? [zone.id, exitId] : [exitId, zone.id];
      pairs.set(`${mapAId}|${mapBId}`, { mapAId, mapBId });
    }
  }

  const stored = await prisma.connection.findMany({ where: { kind: "exit" }, select: { mapAId: true, mapBId: true } });
  for (const { mapAId, mapBId } of stored) {
    pairs.delete(`${mapAId}|${mapBId}`);
    pairs.delete(`${mapBId}|${mapAId}`);
  }

  if (pairs.size === 0) return;
  await prisma.connection.createMany({
    data: [...pairs.values()].map((pair) => ({ ...pair, kind: "exit", timesSeen: 0, source: "game" })),
    skipDuplicates: true
  });
}

// Game values of every content field (null for chests and gathering spots).
function gameContents(zone: Zone | undefined): Record<ContentField, unknown> {
  return {
    tier: zone?.tier ?? null,
    quality: zone?.quality ?? null,
    resources: zone?.resources ?? null,
    dens: zone?.dens ?? null,
    chests: null,
    gathering: null
  };
}

function contentData(field: ContentField, value: unknown) {
  return field === "tier" || field === "quality" ? (value ?? null) : json(value);
}

// Brings the maps table in line with data/zones.json: game columns and contents
// follow the game data, except contents a player edited.
// Only world maps are kept: dungeons, islands, arenas and other instances
// (color "other") never take part in a connection, and most have no real name.
// Maps gone from the game data are dropped unless a connection still uses them.
async function sync(): Promise<void> {
  const world = zones.filter((zone) => zone.color !== "other");
  await prisma.map.deleteMany({
    where: {
      id: { notIn: world.map((zone) => zone.id) },
      NOT: { id: { startsWith: NAME_ONLY_PREFIX } },
      connectionsA: { none: {} },
      connectionsB: { none: {} }
    }
  });

  const rows = new Map((await prisma.map.findMany()).map((row) => [row.id, row]));
  const nameOnly = new Map(
    [...rows.values()].filter((row) => row.id.startsWith(NAME_ONLY_PREFIX)).map((row) => [nameKey(row.name), row])
  );
  const creates: Prisma.MapCreateManyInput[] = [];
  const updates: Prisma.PrismaPromise<MapRow>[] = [];

  for (const zone of world) {
    let row = rows.get(zone.id);
    const known = !row ? nameOnly.get(nameKey(zone.name)) : undefined;
    if (known) {
      // A map known only by name is now in the game data: it takes its id, and its
      // connections follow (ON UPDATE CASCADE).
      row = await prisma.map.update({ where: { id: known.id }, data: { id: zone.id } });
    }

    const contents = gameContents(zone);
    if (!row) {
      creates.push({
        id: zone.id,
        ...gameColumns(zone),
        tier: zone.tier ?? null,
        quality: zone.quality ?? null,
        resources: json(zone.resources),
        dens: json(zone.dens)
      });
      continue;
    }

    // Rows edited before edited_fields existed: what differs from the game data.
    const edited =
      row.updatedBy !== null && row.editedFields.length === 0
        ? CONTENT_FIELDS.filter((field) => row[field] !== null && !sameValue(row[field], contents[field]))
        : (row.editedFields as ContentField[]);

    const data: Record<string, unknown> = {};
    for (const [field, value] of Object.entries(gameColumns(zone))) {
      if (!sameValue(row[field as keyof MapRow], value)) data[field] = value;
    }
    for (const field of GAME_FIELDS) {
      if (!edited.includes(field) && !sameValue(row[field], contents[field])) data[field] = contentData(field, contents[field]);
    }
    if (!sameValue(edited, row.editedFields)) data.editedFields = edited;
    if (Object.keys(data).length > 0) updates.push(prisma.map.update({ where: { id: zone.id }, data }));
  }

  if (creates.length > 0) await prisma.map.createMany({ data: creates, skipDuplicates: true });
  if (updates.length > 0) await prisma.$transaction(updates);
  await syncGameExits();
}

let synced: Promise<void> | undefined;

// Runs the sync once per server start (again after a failure).
export function syncMaps(): Promise<void> {
  synced ??= sync().catch((error: unknown) => {
    synced = undefined;
    throw error;
  });
  return synced;
}

// Connections need a row for both maps. Roads ids missing from zones.json (a map
// added by a game patch) get a placeholder until the next `pnpm zones:update`.
export async function ensureMaps(ids: string[]): Promise<void> {
  await syncMaps();
  const missing = ids.filter((id) => !getZone(id));
  if (missing.length === 0) return;

  await prisma.map.createMany({
    data: missing.map((id) => ({ id, name: id, type: "", color: id.startsWith("TNL-") ? "road" : "other" })),
    skipDuplicates: true
  });
}

export function toMapDto(row: MapRow): Zone {
  const edited = row.editedFields as ContentField[];
  const optional = (value: unknown) => value ?? undefined;
  return {
    id: row.id,
    name: row.name,
    type: row.type,
    color: row.color as ZoneColor,
    deep: row.deep || undefined,
    exits: row.exits.length > 0 ? row.exits : undefined,
    pos: row.worldX !== null && row.worldY !== null ? [row.worldX, row.worldY] : undefined,
    tier: optional(row.tier) as Zone["tier"],
    quality: optional(row.quality) as Zone["quality"],
    resources: optional(row.resources) as Zone["resources"],
    dens: optional(row.dens) as Zone["dens"],
    chests: optional(row.chests) as Zone["chests"],
    gathering: optional(row.gathering) as Zone["gathering"],
    albionmapsSlug: optional(row.albionmapsSlug) as string | undefined,
    edited: edited.length > 0 ? edited : undefined,
    updatedBy: edited.length > 0 ? row.updatedBy : undefined,
    updatedAt: edited.length > 0 ? row.updatedAt.toISOString() : undefined
  };
}

export async function getMaps(ids: string[]): Promise<Zone[]> {
  await syncMaps();
  return (await prisma.map.findMany({ where: { id: { in: ids } } })).map(toMapDto);
}

// Cities are included because walked exits can end at a city gate.
export async function listMaps(): Promise<Zone[]> {
  await syncMaps();
  const rows = await prisma.map.findMany({ orderBy: { id: "asc" } });
  return rows.map(toMapDto);
}

// Null resets a field: game fields to the game data, chests and gathering spots to
// unknown.
export async function updateMap(id: string, changes: MapChanges, updatedBy: string | null): Promise<Zone | null> {
  await syncMaps();
  const row = await prisma.map.findUnique({ where: { id } });
  if (!row) return null;

  const game = gameContents(getZone(id));
  const edited = new Set(row.editedFields);
  const data: Record<string, unknown> = {};
  for (const field of CONTENT_FIELDS) {
    const value = changes[field];
    if (value === undefined) continue;
    data[field] = contentData(field, value ?? game[field]);
    if (value === null) edited.delete(field);
    else edited.add(field);
  }

  const updated = await prisma.map.update({
    where: { id },
    data: { ...data, editedFields: [...edited], updatedBy: edited.size > 0 ? updatedBy : null }
  });
  return toMapDto(updated);
}
