import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { deleteConnection, updateConnection } from "@/lib/connections";
import { errorResponse, readJsonObject, readSize, readTimeLeftMinutes, unauthorized } from "@/lib/http";

type Context = { params: Promise<{ id: string }> };

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const notFound = () => errorResponse(404, "Portal not found.");

export async function PATCH(request: NextRequest, { params }: Context) {
  if (!(await authorize(request)).ok) return unauthorized();

  const { id } = await params;
  if (!UUID.test(id)) return notFound();

  const body = await readJsonObject(request);
  const size = body && "size" in body ? readSize(body.size) : undefined;
  const timeLeftMinutes = body && "timeLeftMinutes" in body ? readTimeLeftMinutes(body.timeLeftMinutes) : undefined;

  const invalidSize = body !== null && "size" in body && size === undefined;
  const invalidTime = body !== null && "timeLeftMinutes" in body && timeLeftMinutes === undefined;
  if (!body || invalidSize || invalidTime || (size === undefined && timeLeftMinutes === undefined)) {
    return errorResponse(400, "Expected size (2, 7, 20 or null) and/or timeLeftMinutes (1-1440).");
  }

  const connection = await updateConnection(id, { size, timeLeftMinutes });
  return connection ? NextResponse.json({ connection }) : notFound();
}

export async function DELETE(request: NextRequest, { params }: Context) {
  if (!(await authorize(request)).ok) return unauthorized();

  const { id } = await params;
  const result = UUID.test(id) ? await deleteConnection(id) : "not-found";
  if (result === "game-exit") {
    return errorResponse(409, "This exit is part of the game world, so it always stays on the map.");
  }
  if (result === "locked") {
    return errorResponse(409, "This portal's closing time was read in game, so it stays on the map until it closes.");
  }
  return result === "deleted" ? NextResponse.json({ ok: true }) : notFound();
}
