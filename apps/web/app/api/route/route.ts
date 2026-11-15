import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { listActiveConnections } from "@/lib/connections";
import { errorResponse, readZoneId, unauthorized } from "@/lib/http";
import { listMaps } from "@/lib/maps";
import { findRoutes, isEmptyGoal, readRouteParams, type RouteResponse } from "@/lib/route";

export const dynamic = "force-dynamic";

// Routes from a map to the nearest maps that match a goal, for the desktop client
// (the web page computes the same routes in the browser with lib/route.ts).
//
//   /api/route?from=TNL-168&kinds=blue,yellow,rest,smuggler,city     nearest safe zone
//   /api/route?from=3004&kinds=black&tierMin=8&qualities=5,6         nearest T8 black zone, Q5 or Q6
//   /api/route?from=3004&kinds=road&maxHops=4&limit=200              every road within 4 jumps
//
// Other parameters: tierMax, name (map search words), zone (one map), prefer=safest,
// party (2, 7 or 20), minLeft (minutes a portal must stay open, 10 by default).
// A map that leads nowhere, or is not on the map, gets an empty list.
export async function GET(request: NextRequest) {
  if (!(await authorize(request)).ok) return unauthorized();

  const params = request.nextUrl.searchParams;
  const fromId = readZoneId(params.get("from"));
  const query = readRouteParams(params);
  if (!fromId || !query) return errorResponse(400, "Expected from (a map id) and a valid goal.");
  // Without a goal every map matches, which only makes sense within a number of jumps.
  if (isEmptyGoal(query.goal) && query.options.maxHops === undefined) {
    return errorResponse(400, "Expected a goal: kinds, tierMin, tierMax, qualities, name or zone (or maxHops).");
  }

  const [maps, connections] = await Promise.all([listMaps(), listActiveConnections()]);
  const now = Date.now();
  const routes = findRoutes({
    zones: new Map(maps.map((map) => [map.id, map])),
    connections,
    now,
    fromId,
    goal: query.goal,
    options: query.options
  });

  const response: RouteResponse = { from: fromId, routes, serverTime: new Date(now).toISOString() };
  return NextResponse.json(response);
}
