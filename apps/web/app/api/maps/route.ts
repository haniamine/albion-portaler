import { NextResponse, type NextRequest } from "next/server";
import { isAuthorized } from "@/lib/auth";
import { unauthorized } from "@/lib/http";
import { listMaps } from "@/lib/maps";

export const dynamic = "force-dynamic";

// Every map with the players' corrections applied (cities included: walked exits
// can end at a city gate).
export async function GET(request: NextRequest) {
  if (!isAuthorized(request)) return unauthorized();
  return NextResponse.json({ maps: await listMaps() });
}
