import { createHash, randomBytes, timingSafeEqual } from "node:crypto";
import { cookies } from "next/headers";
import type { NextRequest } from "next/server";
import { cache } from "react";
import { prisma } from "./db";

// Two independent things:
// - Accounts: a browser keeps a session token in a cookie, the desktop client sends one
//   as a Bearer token (POST /api/auth/client). Only its hash is stored (sessions table).
// - The optional shared access key (PORTALER_ACCESS_KEY) that locks the whole site: the
//   browser keeps a hash of it in a cookie, the client sends the key as a Bearer token.
//   A signed-in player passes it too.
export const ACCESS_COOKIE = "portaler_access";
export const SESSION_COOKIE = "portaler_session";

const SESSION_DAYS = { web: 30, client: 180 } as const;
export type SessionKind = keyof typeof SESSION_DAYS;

export type SessionUser = {
  id: string;
  username: string;
  email: string;
  avatarUrl: string | null;
  createdAt: Date;
};

const USER_FIELDS = { id: true, username: true, email: true, avatarUrl: true, createdAt: true } as const;

export function getAccessKey(): string | null {
  const key = process.env.PORTALER_ACCESS_KEY?.trim();
  return key ? key : null;
}

export function accessToken(key: string): string {
  return createHash("sha256").update(`albion-portaler:${key}`).digest("hex");
}

export function safeEqual(a: string, b: string): boolean {
  const left = Buffer.from(a);
  const right = Buffer.from(b);
  return left.length === right.length && timingSafeEqual(left, right);
}

export function isValidAccessCookie(value: string | undefined): boolean {
  const key = getAccessKey();
  if (!key) return true;
  return value !== undefined && safeEqual(value, accessToken(key));
}

function hashToken(token: string): string {
  return createHash("sha256").update(token).digest("hex");
}

export async function createSession(userId: string, kind: SessionKind): Promise<{ token: string; expiresAt: Date }> {
  const token = randomBytes(32).toString("base64url");
  const expiresAt = new Date(Date.now() + SESSION_DAYS[kind] * 24 * 3_600_000);
  await prisma.session.create({ data: { tokenHash: hashToken(token), userId, kind, expiresAt } });
  return { token, expiresAt };
}

export async function deleteSession(token: string): Promise<void> {
  await prisma.session.deleteMany({ where: { tokenHash: hashToken(token) } });
}

export async function findSessionUser(token: string | undefined): Promise<SessionUser | null> {
  if (!token || token.length > 100) return null;
  const session = await prisma.session.findUnique({
    where: { tokenHash: hashToken(token) },
    select: { expiresAt: true, user: { select: USER_FIELDS } }
  });
  return session && session.expiresAt > new Date() ? session.user : null;
}

export async function setSessionCookie(token: string, expiresAt: Date, isHttps: boolean): Promise<void> {
  (await cookies()).set(SESSION_COOKIE, token, {
    httpOnly: true,
    sameSite: "lax",
    secure: isHttps,
    path: "/",
    expires: expiresAt
  });
}

// The signed-in player of this page request (one query per request).
export const getCurrentUser = cache(async (): Promise<SessionUser | null> => {
  return findSessionUser((await cookies()).get(SESSION_COOKIE)?.value);
});

// Pages: may this browser see the site?
export async function hasSiteAccess(): Promise<boolean> {
  if (!getAccessKey()) return true;
  return isValidAccessCookie((await cookies()).get(ACCESS_COOKIE)?.value) || (await getCurrentUser()) !== null;
}

// API routes: who is calling (a signed-in browser or client), and may they use the API.
export async function authorize(request: NextRequest): Promise<{ ok: boolean; user: SessionUser | null }> {
  const key = getAccessKey();
  const header = request.headers.get("authorization") ?? "";
  const bearer = header.startsWith("Bearer ") ? header.slice("Bearer ".length).trim() : null;

  if (bearer && key && safeEqual(bearer, key)) return { ok: true, user: null };
  const user = await findSessionUser(bearer ?? request.cookies.get(SESSION_COOKIE)?.value);
  const ok = !key || user !== null || isValidAccessCookie(request.cookies.get(ACCESS_COOKIE)?.value);
  return { ok, user };
}
