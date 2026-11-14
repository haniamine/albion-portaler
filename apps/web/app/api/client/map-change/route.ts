import { NextResponse, type NextRequest } from "next/server";
import { isAuthorized } from "@/lib/auth";
import { recordSighting } from "@/lib/connections";
import {
  errorResponse,
  readDate,
  readJsonObject,
  readName,
  readSize,
  readSlotsLeft,
  readZoneId,
  unauthorized
} from "@/lib/http";

// Called by the desktop client each time the player walks through an exit or
// portal (a ChangeCluster request/response pair). Teleports are never sent.
// size, slotsLeft and expiresAt are included when the client read the portal's tooltip.
export async function POST(request: NextRequest) {
  if (!isAuthorized(request)) return unauthorized();

  const body = await readJsonObject(request);
  const fromZoneId = readZoneId(body?.fromZoneId);
  const toZoneId = readZoneId(body?.toZoneId);
  if (!fromZoneId || !toZoneId) {
    return errorResponse(400, "Expected fromZoneId and toZoneId.");
  }

  const result = await recordSighting({
    fromZoneId,
    toZoneId,
    walked: true,
    observedAt: readDate(body?.observedAt),
    reportedBy: readName(body?.character),
    size: readSize(body?.size) ?? undefined,
    slotsLeft: readSlotsLeft(body?.slotsLeft),
    expiresAt: readDate(body?.expiresAt)
  });

  return NextResponse.json(result);
}
