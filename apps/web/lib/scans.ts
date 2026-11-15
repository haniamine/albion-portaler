import { prisma } from "./db";

export type ScanKind = "walk" | "tooltip" | "minimap";

export type ScanInput = {
  kind: ScanKind;
  mapId: string;
  toMapId?: string | null;
  portalCount?: number;
};

// Logs the client reports that stored something, for the profile, statistics and XP.
// A failure here never fails the report itself.
export async function recordScans(
  scans: ScanInput[],
  by: { userId: string | null; character: string | null; observedAt?: Date }
): Promise<void> {
  if (scans.length === 0) return;
  const now = new Date();
  const observedAt = by.observedAt && by.observedAt <= now ? by.observedAt : now;
  try {
    await prisma.scan.createMany({
      data: scans.map((scan) => ({
        userId: by.userId,
        character: by.character,
        kind: scan.kind,
        mapId: scan.mapId,
        toMapId: scan.toMapId ?? null,
        portalCount: scan.portalCount ?? null,
        observedAt
      }))
    });
  } catch (error) {
    console.error("Could not log scans", error);
  }
}

export type ProfileStats = {
  total: number;
  byKind: Record<ScanKind, number>;
  maps: number;
  characters: string[];
  lastScanAt: Date | null;
};

export async function profileStats(userId: string): Promise<ProfileStats> {
  const [byKind, maps, characters, last] = await Promise.all([
    prisma.scan.groupBy({ by: ["kind"], where: { userId }, _count: { _all: true } }),
    prisma.scan.findMany({ where: { userId }, distinct: ["mapId"], select: { mapId: true } }),
    prisma.scan.findMany({
      where: { userId, character: { not: null } },
      distinct: ["character"],
      select: { character: true },
      orderBy: { character: "asc" }
    }),
    prisma.scan.findFirst({ where: { userId }, orderBy: { observedAt: "desc" }, select: { observedAt: true } })
  ]);

  const counts: Record<ScanKind, number> = { walk: 0, tooltip: 0, minimap: 0 };
  for (const row of byKind) {
    if (row.kind in counts) counts[row.kind as ScanKind] = row._count._all;
  }
  return {
    total: counts.walk + counts.tooltip + counts.minimap,
    byKind: counts,
    maps: maps.length,
    characters: characters.flatMap((row) => (row.character ? [row.character] : [])),
    lastScanAt: last?.observedAt ?? null
  };
}

export async function recentScans(userId: string, take = 25) {
  return prisma.scan.findMany({
    where: { userId },
    orderBy: { observedAt: "desc" },
    take,
    select: { id: true, kind: true, mapId: true, toMapId: true, portalCount: true, character: true, observedAt: true }
  });
}
