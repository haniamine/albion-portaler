import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { recordSighting } from "@/lib/connections";
import {
  errorResponse,
  readDate,
  readJsonObject,
  readName,
  readSize,
  readSlotsLeft,
  readZoneId,
  signInRequired
} from "@/lib/http";
import { recordScans } from "@/lib/scans";
import type { ConnectionDto } from "@/lib/types";

const MAX_PORTALS = 50;

// Called by the desktop client with the portals of a map read from their in-game
// tooltips: { zoneId, observedAt, character, portals: [{ toZoneId, size, slotsLeft, expiresAt }] }.
export async function POST(request: NextRequest) {
  const { user } = await authorize(request);
  if (!user) return signInRequired();

  const body = await readJsonObject(request);
  const zoneId = readZoneId(body?.zoneId);
  const portals = Array.isArray(body?.portals) ? body.portals : null;
  if (!zoneId || !portals || portals.length > MAX_PORTALS) {
    return errorResponse(400, `Expected zoneId and up to ${MAX_PORTALS} portals.`);
  }

  const observedAt = readDate(body?.observedAt);
  const reportedBy = readName(body?.character);
  const connections: ConnectionDto[] = [];
  let skipped = 0;

  for (const portal of portals as unknown[]) {
    const item = portal !== null && typeof portal === "object" ? (portal as Record<string, unknown>) : {};
    const toZoneId = readZoneId(item.toZoneId);
    const result = toZoneId
      ? await recordSighting({
          fromZoneId: zoneId,
          toZoneId,
          walked: false,
          observedAt,
          reportedBy,
          size: readSize(item.size) ?? undefined,
          slotsLeft: readSlotsLeft(item.slotsLeft),
          expiresAt: readDate(item.expiresAt)
        })
      : null;

    if (result?.connection) connections.push(result.connection);
    else skipped++;
  }

  await recordScans(
    connections.map((connection) => ({
      kind: "tooltip",
      mapId: zoneId,
      toMapId: connection.zoneA === zoneId ? connection.zoneB : connection.zoneA
    })),
    { userId: user.id, character: reportedBy, observedAt }
  );

  return NextResponse.json({ stored: connections.length, skipped, connections });
}
