import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { errorResponse, unauthorized } from "@/lib/http";
import { deleteUnknownPortal } from "@/lib/unknown-portals";

type Context = { params: Promise<{ id: string }> };

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// "????" portals are only minimap sightings, so a wrong one can be removed by hand.
export async function DELETE(request: NextRequest, { params }: Context) {
  if (!(await authorize(request)).ok) return unauthorized();

  const { id } = await params;
  if (!UUID.test(id) || !(await deleteUnknownPortal(id))) return errorResponse(404, "Portal not found.");
  return NextResponse.json({ ok: true });
}
