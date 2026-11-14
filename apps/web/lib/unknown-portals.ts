import type { Connection } from "@prisma/client";
import { prisma } from "./db";
import { ensureMaps } from "./maps";
import type { UnknownPortalDto } from "./types";
import type { PortalSize } from "./zone-colors";
import { isPortalZone, isRoadConnection } from "./zones";

// "????" portals are connections with mapBId null: a portal counted in mapA (minimap
// icon or network) whose destination is not known yet.

// Same bound as a first-sighted portal: a counted portal closes within 24h.
const UNKNOWN_MAX_LIFETIME_MS = 24 * 60 * 60 * 1000;
const MAX_SCAN_AGE_MS = 10 * 60 * 1000;

export interface MinimapIcon {
  size: PortalSize | null;
}

export function toUnknownDto(portal: Connection): UnknownPortalDto {
  return {
    id: portal.id,
    zoneId: portal.mapAId,
    size: (portal.size as PortalSize | null) ?? null,
    seenAt: portal.firstSeenAt.toISOString(),
    // Always set for "????" rows (first count + 24h).
    expiresAt: (portal.expiresAt ?? portal.firstSeenAt).toISOString(),
    reportedBy: portal.reportedBy
  };
}

export async function listUnknownPortals(zoneId?: string): Promise<UnknownPortalDto[]> {
  const portals = await prisma.connection.findMany({
    where: { mapBId: null, expiresAt: { gt: new Date() }, ...(zoneId ? { mapAId: zoneId } : {}) },
    orderBy: { firstSeenAt: "asc" }
  });
  return portals.map(toUnknownDto);
}

// The "????" portal of zoneId that a newly identified portal of this size is most
// likely to be: same size first, then unknown size, then (size unknown) the oldest.
export async function findUnknownPortal(zoneId: string, size: number | null, at: Date): Promise<Connection | null> {
  const candidates = await prisma.connection.findMany({
    where: { mapAId: zoneId, mapBId: null, expiresAt: { gt: at } },
    orderBy: { firstSeenAt: "asc" }
  });
  return size === null
    ? (candidates[0] ?? null)
    : (candidates.find((candidate) => candidate.size === size) ??
        candidates.find((candidate) => candidate.size === null) ??
        null);
}

// Pairs each item with one of `known` of the same size first, then with a known of
// unknown size, then (for items without a size) with any known left. Returns the
// items left unmatched.
function unmatched<T extends { size: number | null }>(items: T[], known: { size: number | null }[]): T[] {
  const pool = [...known];
  const take = (test: (size: number | null) => boolean) => {
    const index = pool.findIndex((entry) => test(entry.size));
    if (index === -1) return false;
    pool.splice(index, 1);
    return true;
  };

  const left = items.filter((item) => item.size === null || !take((size) => size === item.size));
  const stillLeft = left.filter((item) => item.size === null || !take((size) => size === null));
  return stillLeft.filter((item) => item.size !== null || !take(() => true));
}

// The portals counted in a map by the desktop client on arrival (minimap icons or
// network objects). They replace the map's earlier "????" portals, minus the
// portals already identified.
export async function recordMinimapScan(input: {
  zoneId: string;
  icons: MinimapIcon[];
  observedAt?: Date;
  reportedBy: string | null;
}): Promise<UnknownPortalDto[] | null> {
  if (!isPortalZone(input.zoneId)) return null;
  await ensureMaps([input.zoneId]);

  const now = Date.now();
  const observed = input.observedAt?.getTime();
  const seenAt = new Date(observed !== undefined && observed <= now && observed >= now - MAX_SCAN_AGE_MS ? observed : now);

  const identified = (
    await prisma.connection.findMany({
      where: {
        kind: "portal",
        mapBId: { not: null },
        expiresAt: { gt: seenAt },
        OR: [{ mapAId: input.zoneId }, { mapBId: input.zoneId }]
      },
      select: { mapAId: true, mapBId: true, size: true }
    })
  ).filter((connection) => isRoadConnection(connection.mapAId, connection.mapBId!));
  const fresh = unmatched(input.icons, identified);

  const [, created] = await prisma.$transaction([
    prisma.connection.deleteMany({ where: { mapAId: input.zoneId, mapBId: null } }),
    prisma.connection.createManyAndReturn({
      data: fresh.map((icon) => ({
        kind: "portal",
        mapAId: input.zoneId,
        size: icon.size,
        expiresAt: new Date(seenAt.getTime() + UNKNOWN_MAX_LIFETIME_MS),
        firstSeenAt: seenAt,
        lastSeenAt: seenAt,
        source: "count",
        reportedBy: input.reportedBy
      }))
    })
  ]);

  return created.map(toUnknownDto);
}

export async function deleteUnknownPortal(id: string): Promise<boolean> {
  const result = await prisma.connection.deleteMany({ where: { id, mapBId: null } });
  return result.count > 0;
}
