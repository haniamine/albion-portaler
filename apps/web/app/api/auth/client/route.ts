import { NextResponse, type NextRequest } from "next/server";
import { checkCredentials } from "@/lib/accounts";
import { MAX_PASSWORD_LENGTH } from "@/lib/account-rules";
import { createSession, deleteSession } from "@/lib/auth";
import { errorResponse, readJsonObject } from "@/lib/http";

// Sign-in of the desktop client: { username, password } → { token, expiresAt, username }.
// The client then sends the token as "Authorization: Bearer <token>" with its reports.
export async function POST(request: NextRequest) {
  const body = await readJsonObject(request);
  const username = typeof body?.username === "string" ? body.username.slice(0, 40) : "";
  const password = typeof body?.password === "string" ? body.password.slice(0, MAX_PASSWORD_LENGTH + 1) : "";
  if (!username || !password) return errorResponse(400, "Expected username and password.");

  const user = await checkCredentials(username, password);
  if (!user) return errorResponse(401, "Wrong username or password.");

  const { token, expiresAt } = await createSession(user.id, "client");
  return NextResponse.json({ token, expiresAt: expiresAt.toISOString(), username: user.username });
}

// Sign-out of the desktop client: forgets the token it sends.
export async function DELETE(request: NextRequest) {
  const header = request.headers.get("authorization") ?? "";
  if (header.startsWith("Bearer ")) await deleteSession(header.slice("Bearer ".length).trim());
  return NextResponse.json({ ok: true });
}
