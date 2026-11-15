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

// Called by the desktop client each time the player walks through an exit or
// portal (a ChangeCluster request/response pair). Teleports are never sent.
// size, slotsLeft and expiresAt are included when the client read the portal's tooltip.
export async function POST(request: NextRequest) {
  const { user } = await authorize(request);
  if (!user) return signInRequired();

  const body = await readJsonObject(request);
  const fromZoneId = readZoneId(body?.fromZoneId);
  const toZoneId = readZoneId(body?.toZoneId);
  if (!fromZoneId || !toZoneId) {
    return errorResponse(400, "Expected fromZoneId and toZoneId.");
  }

  const observedAt = readDate(body?.observedAt);
  const character = readName(body?.character);
  const result = await recordSighting({
    fromZoneId,
    toZoneId,
    walked: true,
    observedAt,
    reportedBy: character,
    size: readSize(body?.size) ?? undefined,
    slotsLeft: readSlotsLeft(body?.slotsLeft),
    expiresAt: readDate(body?.expiresAt)
  });

  // Roads portals only: walking a static exit is not mapping anything new.
  if (result.connection?.kind === "portal") {
    await recordScans([{ kind: "walk", mapId: fromZoneId, toMapId: toZoneId }], { userId: user.id, character, observedAt });
  }

  return NextResponse.json(result);
}
