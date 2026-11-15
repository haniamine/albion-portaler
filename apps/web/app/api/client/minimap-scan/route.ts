import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import {
  errorResponse,
  readDate,
  readJsonObject,
  readName,
  readSize,
  readZoneId,
  signInRequired
} from "@/lib/http";
import { recordScans } from "@/lib/scans";
import { recordMinimapScan } from "@/lib/unknown-portals";

const MAX_ICONS = 20;

// Called by the desktop client when it arrives in a map and reads the portal icons
// of its minimap (or counts them in the traffic): { zoneId, observedAt, character, portals: [{ size }] }.
// Portals not matched to a known portal of the map become "????" portals.
export async function POST(request: NextRequest) {
  const { user } = await authorize(request);
  if (!user) return signInRequired();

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

  const observedAt = readDate(body?.observedAt);
  const character = readName(body?.character);
  const unknownPortals = await recordMinimapScan({ zoneId, icons, observedAt, reportedBy: character });
  if (!unknownPortals) return errorResponse(400, "Roads portals only open in roads and open-world zones.");

  await recordScans([{ kind: "minimap", mapId: zoneId, portalCount: icons.length }], {
    userId: user.id,
    character,
    observedAt
  });

  return NextResponse.json({ zoneId, unknownPortals });
}
