import type { Connection, Prisma } from "@prisma/client";
import { prisma } from "./db";
import { ensureMaps } from "./maps";
import type { ConnectionDto, MapChangeResponse } from "./types";
import { findUnknownPortal } from "./unknown-portals";
import type { PortalSize } from "./zone-colors";
import { isRoadConnection, isStaticExit } from "./zones";

// tunnelsystem.xml: Roads portals live 12h to 24h (lifetimemin/lifetimemax).
// A portal seen for the first time therefore closes within 24h at the latest.
export const PORTAL_MAX_LIFETIME_MS = 24 * 60 * 60 * 1000;

// Reports queued by an offline client are accepted up to this age.
const MAX_REPORT_AGE_MS = 6 * 60 * 60 * 1000;

function orderPair(first: string, second: string): [string, string] {
  return first < second ? [first, second] : [second, first];
}

function reportTime(observedAt: Date | undefined): Date {
  const now = Date.now();
  const observed = observedAt?.getTime();
  return new Date(observed !== undefined && observed <= now && observed >= now - MAX_REPORT_AGE_MS ? observed : now);
}

// Only rows with both maps known; "????" rows go through toUnknownDto.
export function toDto(connection: Connection & { mapBId: string }): ConnectionDto {
  return {
    id: connection.id,
    kind: connection.kind === "exit" ? "exit" : "portal",
    zoneA: connection.mapAId,
    zoneB: connection.mapBId,
    size: (connection.size as PortalSize | null) ?? null,
    slotsLeft: connection.slotsLeft,
    slotsSeenAt: connection.slotsSeenAt?.toISOString() ?? null,
    expiresAt: connection.expiresAt?.toISOString() ?? null,
    expiresKnown: connection.expiresKnown,
    firstSeenAt: connection.firstSeenAt.toISOString(),
    lastSeenAt: connection.lastSeenAt.toISOString(),
    timesSeen: connection.timesSeen,
    source: connection.source,
    reportedBy: connection.reportedBy
  };
}

const known = (connection: Connection): connection is Connection & { mapBId: string } => connection.mapBId !== null;

export async function purgeExpired(now = new Date()): Promise<void> {
  await prisma.connection.deleteMany({ where: { expiresAt: { lte: now } } });
}

// Every connection, or only those of a map and/or of a kind.
export async function listActiveConnections(zoneId?: string, kind?: "portal" | "exit"): Promise<ConnectionDto[]> {
  await purgeExpired();

  const connections = await prisma.connection.findMany({
    where: {
      mapBId: { not: null },
      ...(kind ? { kind } : {}),
      ...(zoneId ? { OR: [{ mapAId: zoneId }, { mapBId: zoneId }] } : {})
    },
    orderBy: { expiresAt: "asc" }
  });

  return connections.filter(known).map(toDto);
}

// Stores a portal between two maps. A new portal is one of the "????" portals
// counted on each side: the one in fromId becomes this row (keeping its first
// sighting and expiry bound), and one in toId is removed.
async function savePortal(
  fromId: string,
  toId: string,
  observedAt: Date,
  create: Omit<Prisma.ConnectionUncheckedCreateInput, "kind" | "mapAId" | "mapBId">,
  update: Prisma.ConnectionUncheckedUpdateInput
): Promise<{ connection: Connection & { mapBId: string }; isNew: boolean }> {
  const [mapAId, mapBId] = orderPair(fromId, toId);
  await ensureMaps([mapAId, mapBId]);

  // An expired row for the same pair belongs to an older portal: start over.
  await prisma.connection.deleteMany({ where: { mapAId, mapBId, expiresAt: { lte: observedAt } } });
  const existing = await prisma.connection.findUnique({ where: { mapAId_mapBId: { mapAId, mapBId } } });
  if (existing) {
    const connection = await prisma.connection.update({ where: { id: existing.id }, data: update });
    return { connection: { ...connection, mapBId }, isNew: false };
  }

  const size = (create.size as number | null | undefined) ?? null;
  const here = await findUnknownPortal(fromId, size, observedAt);
  const there = await findUnknownPortal(toId, size, observedAt);
  const placeholder = here ?? there;
  if (here && there) await prisma.connection.deleteMany({ where: { id: there.id } });

  const data = { ...create, kind: "portal", mapAId, mapBId };
  if (!placeholder) {
    return { connection: { ...(await prisma.connection.create({ data })), mapBId }, isNew: true };
  }

  const estimate = create.expiresKnown ? undefined : placeholder.expiresAt;
  const connection = await prisma.connection.update({
    where: { id: placeholder.id },
    data: {
      ...data,
      firstSeenAt: placeholder.firstSeenAt,
      ...(estimate && estimate < (create.expiresAt as Date) ? { expiresAt: estimate } : {})
    }
  });
  return { connection: { ...connection, mapBId }, isNew: true };
}

// A connection reported by the desktop client: a Roads portal walked through
// (counts as a use) or read from its in-game tooltip ("scan"), or a static exit
// walked between open-world zones.
export async function recordSighting(input: {
  fromZoneId: string;
  toZoneId: string;
  walked: boolean;
  observedAt?: Date;
  reportedBy: string | null;
  size?: PortalSize;
  slotsLeft?: number;
  expiresAt?: Date;
}): Promise<MapChangeResponse> {
  if (!isRoadConnection(input.fromZoneId, input.toZoneId)) {
    return input.walked && isStaticExit(input.fromZoneId, input.toZoneId)
      ? recordExit(input.fromZoneId, input.toZoneId, input.observedAt, input.reportedBy)
      : { stored: false, reason: "Not an Avalonian Roads portal or a static exit." };
  }

  const now = Date.now();
  const observedAt = reportTime(input.observedAt);
  // Timers read from the game are exact, but never longer than a portal can live.
  const expires = input.expiresAt?.getTime();
  const exactExpiry =
    expires !== undefined && expires > now && expires <= now + PORTAL_MAX_LIFETIME_MS + 10 * 60_000
      ? new Date(expires)
      : undefined;
  const slots =
    input.slotsLeft !== undefined && (!input.size || input.slotsLeft <= input.size)
      ? { slotsLeft: input.slotsLeft, slotsSeenAt: observedAt }
      : {};

  const { connection, isNew } = await savePortal(
    input.fromZoneId,
    input.toZoneId,
    observedAt,
    {
      size: input.size ?? null,
      ...slots,
      expiresAt: exactExpiry ?? new Date(observedAt.getTime() + PORTAL_MAX_LIFETIME_MS),
      expiresKnown: exactExpiry !== undefined,
      firstSeenAt: observedAt,
      lastSeenAt: observedAt,
      timesSeen: input.walked ? 1 : 0,
      source: input.walked ? "client" : "scan",
      reportedBy: input.reportedBy
    },
    {
      lastSeenAt: observedAt,
      ...(input.walked ? { timesSeen: { increment: 1 } } : {}),
      ...(input.size ? { size: input.size } : {}),
      ...slots,
      ...(exactExpiry ? { expiresAt: exactExpiry, expiresKnown: true } : {})
    }
  );

  return { stored: true, isNew, connection: toDto(connection) };
}

async function recordExit(
  fromZoneId: string,
  toZoneId: string,
  observedAt: Date | undefined,
  reportedBy: string | null
): Promise<MapChangeResponse> {
  const walkedAt = reportTime(observedAt);
  const [mapAId, mapBId] = orderPair(fromZoneId, toZoneId);
  await ensureMaps([mapAId, mapBId]);

  const existing = await prisma.connection.findUnique({ where: { mapAId_mapBId: { mapAId, mapBId } }, select: { id: true } });

  const connection = await prisma.connection.upsert({
    where: { mapAId_mapBId: { mapAId, mapBId } },
    create: {
      kind: "exit",
      mapAId,
      mapBId,
      firstSeenAt: walkedAt,
      lastSeenAt: walkedAt,
      timesSeen: 1,
      source: "client",
      reportedBy
    },
    update: { kind: "exit", expiresAt: null, lastSeenAt: walkedAt, timesSeen: { increment: 1 } }
  });

  return { stored: true, isNew: !existing, connection: toDto({ ...connection, mapBId }) };
}

export async function upsertManualConnection(input: {
  zoneA: string;
  zoneB: string;
  size: PortalSize;
  timeLeftMinutes: number;
  reportedBy: string | null;
}): Promise<ConnectionDto> {
  if (!isRoadConnection(input.zoneA, input.zoneB)) {
    throw new ConnectionError("A Roads portal links a road to another road or to an open-world zone.");
  }

  const now = new Date();
  const expiresAt = new Date(now.getTime() + input.timeLeftMinutes * 60_000);
  const { connection } = await savePortal(
    input.zoneA,
    input.zoneB,
    now,
    {
      size: input.size,
      expiresAt,
      expiresKnown: true,
      firstSeenAt: now,
      lastSeenAt: now,
      source: "web",
      reportedBy: input.reportedBy
    },
    { size: input.size, expiresAt, expiresKnown: true, lastSeenAt: now }
  );

  return toDto(connection);
}

export async function updateConnection(
  id: string,
  changes: { size?: PortalSize | null; timeLeftMinutes?: number }
): Promise<ConnectionDto | null> {
  const data: { size?: PortalSize | null; expiresAt?: Date; expiresKnown?: boolean } = {};
  if (changes.size !== undefined) data.size = changes.size;
  if (changes.timeLeftMinutes !== undefined) {
    data.expiresAt = new Date(Date.now() + changes.timeLeftMinutes * 60_000);
    data.expiresKnown = true;
  }

  // Exits never close, so they take no timer.
  const result = await prisma.connection.updateManyAndReturn({
    where: { id, mapBId: { not: null }, ...(data.expiresAt ? { kind: "portal" } : {}) },
    data
  });
  return result[0] && known(result[0]) ? toDto(result[0]) : null;
}

// Walked exits and portals with an estimated (dashed) timer can be removed by hand.
// A portal whose closing time was read in game stays until it closes, and an exit
// listed in the game data always exists.
export async function deleteConnection(id: string): Promise<"deleted" | "locked" | "game-exit" | "not-found"> {
  const exit = await prisma.connection.findFirst({ where: { id, kind: "exit" }, select: { mapAId: true, mapBId: true } });
  if (exit?.mapBId && isStaticExit(exit.mapAId, exit.mapBId)) return "game-exit";

  const result = await prisma.connection.deleteMany({
    where: { id, mapBId: { not: null }, OR: [{ kind: "exit" }, { expiresKnown: false }] }
  });
  if (result.count > 0) return "deleted";

  const locked = await prisma.connection.findFirst({ where: { id, mapBId: { not: null } }, select: { id: true } });
  return locked ? "locked" : "not-found";
}

export class ConnectionError extends Error {}
