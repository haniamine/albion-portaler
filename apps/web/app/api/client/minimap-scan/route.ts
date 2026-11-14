import { NextResponse, type NextRequest } from "next/server";
import { isAuthorized } from "@/lib/auth";
import {
  errorResponse,
  readDate,
  readJsonObject,
  readName,
  readSize,
  readZoneId,
  unauthorized
} from "@/lib/http";
import { recordMinimapScan } from "@/lib/unknown-portals";

const MAX_ICONS = 20;

// Called by the desktop client when it arrives in a map and reads the portal icons
// of its minimap (or counts them in the traffic): { zoneId, observedAt, character, portals: [{ size }] }.
// Portals not matched to a known portal of the map become "????" portals.
export async function POST(request: NextRequest) {
  if (!isAuthorized(request)) return unauthorized();

  const body = await readJsonObject(request);
  const zoneId = readZoneId(body?.zoneId);
  const portals = Array.isArray(body?.portals) ? (body.portals as unknown[]) : null;
  if (!zoneId || !portals || portals.length > MAX_ICONS) {
    return errorResponse(400, `Expected zoneId and up to ${MAX_ICONS} portals.`);
  }

  const icons = portals.map((portal) => {
    const item = portal !== null && typeof portal === "object" ? (portal as Record<string, unknown>) : {};
    return { size: readSize(item.size) ?? null };
  });

  const unknownPortals = await recordMinimapScan({
    zoneId,
    icons,
    observedAt: readDate(body?.observedAt),
    reportedBy: readName(body?.character)
  });
  if (!unknownPortals) return errorResponse(400, "Roads portals only open in roads and open-world zones.");

  return NextResponse.json({ zoneId, unknownPortals });
}
