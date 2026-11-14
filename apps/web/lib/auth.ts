import { createHash, timingSafeEqual } from "node:crypto";
import type { NextRequest } from "next/server";

// A single shared key protects the map. The browser keeps a hash of it in a
// cookie; the desktop client sends the key itself as a Bearer token.
export const ACCESS_COOKIE = "portaler_access";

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

export function isAuthorized(request: NextRequest): boolean {
  const key = getAccessKey();
  if (!key) return true;

  const header = request.headers.get("authorization") ?? "";
  if (header.startsWith("Bearer ") && safeEqual(header.slice("Bearer ".length).trim(), key)) {
    return true;
  }

  return isValidAccessCookie(request.cookies.get(ACCESS_COOKIE)?.value);
}
