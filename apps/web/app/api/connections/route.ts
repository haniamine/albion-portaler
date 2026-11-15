import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { ConnectionError, listActiveConnections, upsertManualConnection } from "@/lib/connections";
import {
  errorResponse,
  readJsonObject,
  readName,
  readSize,
  readTimeLeftMinutes,
  readZoneId,
  unauthorized
} from "@/lib/http";
import { getMaps } from "@/lib/maps";
import { listUnknownPortals } from "@/lib/unknown-portals";
import { getZone } from "@/lib/zones";

export async function GET(request: NextRequest) {
  if (!(await authorize(request)).ok) return unauthorized();

  const zoneParam = request.nextUrl.searchParams.get("zone");
  const zoneId = zoneParam === null ? undefined : readZoneId(zoneParam);
  if (zoneId === null) return errorResponse(400, "Invalid zone id.");

  // ?kind=portal leaves the static exits out (the desktop client has them in its game data).
  const kindParam = request.nextUrl.searchParams.get("kind");
  if (kindParam !== null && kindParam !== "portal" && kindParam !== "exit") return errorResponse(400, "Invalid kind.");

  const connections = await listActiveConnections(zoneId, kindParam ?? undefined);
  const unknownPortals = await listUnknownPortals(zoneId);
  // With ?zone, the contents (chests, gathering spots, dens) of that map and of the maps
  // it leads to, for the desktop client.
  const maps = zoneId
    ? await getMaps([zoneId, ...connections.flatMap((c) => [c.zoneA, c.zoneB]), ...(getZone(zoneId)?.exits ?? [])])
    : undefined;
  return NextResponse.json({ connections, unknownPortals, maps, serverTime: new Date().toISOString() });
}

export async function POST(request: NextRequest) {
  if (!(await authorize(request)).ok) return unauthorized();

  const body = await readJsonObject(request);
  const zoneA = readZoneId(body?.zoneA);
  const zoneB = readZoneId(body?.zoneB);
  const size = readSize(body?.size);
  const timeLeftMinutes = readTimeLeftMinutes(body?.timeLeftMinutes);

  if (!zoneA || !zoneB || !size || !timeLeftMinutes) {
    return errorResponse(400, "Expected zoneA, zoneB, size (2, 7 or 20) and timeLeftMinutes (1-1440).");
  }

  try {
    const connection = await upsertManualConnection({
      zoneA,
      zoneB,
      size,
      timeLeftMinutes,
      reportedBy: readName(body?.reportedBy) ?? "web"
    });
    return NextResponse.json({ connection }, { status: 201 });
  } catch (error) {
    if (error instanceof ConnectionError) return errorResponse(400, error.message);
    throw error;
  }
}
