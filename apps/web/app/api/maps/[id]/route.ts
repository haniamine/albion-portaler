import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { errorResponse, readCounts, readJsonObject, readName, readTier, readZoneId, unauthorized } from "@/lib/http";
import { updateMap, type MapChanges } from "@/lib/maps";
import { CHEST_RARITIES, DEN_KINDS, RESOURCE_TYPES, ZONE_QUALITIES, type ZoneResource } from "@/lib/zone-colors";
import { getZone } from "@/lib/zones";

type Context = { params: Promise<{ id: string }> };

const MAX_RESOURCES = 40;

function readResources(value: unknown): ZoneResource[] | undefined {
  if (!Array.isArray(value) || value.length > MAX_RESOURCES) return undefined;

  const resources: ZoneResource[] = [];
  for (const item of value as unknown[]) {
    const entry = item !== null && typeof item === "object" ? (item as Record<string, unknown>) : {};
    const type = RESOURCE_TYPES.find((resourceType) => resourceType === entry.type);
    const tier = readTier(entry.tier);
    const count = entry.count;
    if (!type || !tier || typeof count !== "number" || !Number.isInteger(count) || count < 1 || count > 99) {
      return undefined;
    }
    resources.push({ type, tier, count });
  }
  return resources;
}

// Each field is optional; null resets it to the game data.
const FIELDS: { [K in keyof MapChanges]-?: (value: unknown) => MapChanges[K] | undefined } = {
  tier: readTier,
  quality: (value) => ZONE_QUALITIES.find((quality) => quality === (typeof value === "number" ? String(value) : value)),
  resources: readResources,
  dens: (value) => readCounts(value, DEN_KINDS, 20),
  chests: (value) => readCounts(value, CHEST_RARITIES, 50),
  gathering: (value) => readCounts(value, RESOURCE_TYPES, 20)
};

export async function PATCH(request: NextRequest, { params }: Context) {
  const { ok, user } = await authorize(request);
  if (!ok) return unauthorized();

  const mapId = readZoneId((await params).id);
  const zone = mapId ? getZone(mapId) : undefined;
  if (!mapId || !zone || zone.color === "other") return errorResponse(404, "Map not found.");

  const body = await readJsonObject(request);
  const changes: Record<string, unknown> = {};
  for (const [field, read] of Object.entries(FIELDS)) {
    if (!body || !(field in body)) continue;
    const value = body[field] === null ? null : (read as (value: unknown) => unknown)(body[field]);
    if (value === undefined) return errorResponse(400, `Invalid ${field}.`);
    changes[field] = value;
  }

  if (Object.keys(changes).length === 0) {
    return errorResponse(400, "Expected tier, quality, resources, dens, chests and/or gathering (null resets to game data).");
  }

  const map = await updateMap(mapId, changes as MapChanges, user?.username ?? readName(body?.updatedBy) ?? "web");
  return map ? NextResponse.json({ map }) : errorResponse(404, "Map not found.");
}
