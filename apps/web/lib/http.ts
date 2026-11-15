import { NextResponse } from "next/server";
import { PORTAL_SIZES, type PortalSize } from "./zone-colors";

export function errorResponse(status: number, error: string) {
  return NextResponse.json({ error }, { status });
}

export const unauthorized = () => errorResponse(401, "Missing or invalid access key.");

// The desktop client reports scans only for a signed-in player.
export const signInRequired = () => errorResponse(401, "Sign in to the desktop client to send scans.");

export async function readJsonObject(request: Request): Promise<Record<string, unknown> | null> {
  try {
    const body: unknown = await request.json();
    return body !== null && typeof body === "object" && !Array.isArray(body)
      ? (body as Record<string, unknown>)
      : null;
  } catch {
    return null;
  }
}

// Cluster ids look like "TNL-168", "3004" or "@HIDEOUT@3315@<guid>".
export function readZoneId(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const id = value.trim();
  return id.length > 0 && id.length <= 120 && /^[\w@.\-]+$/.test(id) ? id : null;
}

export function readSize(value: unknown): PortalSize | null | undefined {
  if (value === null) return null;
  return PORTAL_SIZES.find((size) => size === value);
}

// Free slots read from a portal tooltip: 0 up to the largest portal size (20).
export function readSlotsLeft(value: unknown): number | undefined {
  return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 20 ? value : undefined;
}

export function readTimeLeftMinutes(value: unknown): number | undefined {
  return typeof value === "number" && Number.isInteger(value) && value >= 1 && value <= 24 * 60
    ? value
    : undefined;
}

export function readDate(value: unknown): Date | undefined {
  if (typeof value !== "string") return undefined;
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? undefined : date;
}

export function readName(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const name = value.trim().slice(0, 40);
  return name.length > 0 ? name : null;
}

export function readTier(value: unknown): number | undefined {
  return typeof value === "number" && Number.isInteger(value) && value >= 1 && value <= 8 ? value : undefined;
}

// { key: count } using only the given keys, e.g. chests { "common": 2, "largeGold": 1 }.
// Undefined when the value is not such an object.
export function readCounts<K extends string>(
  value: unknown,
  keys: readonly K[],
  max: number
): Partial<Record<K, number>> | undefined {
  if (value === null || typeof value !== "object" || Array.isArray(value)) return undefined;

  const counts: Partial<Record<K, number>> = {};
  for (const [key, count] of Object.entries(value)) {
    const valid = typeof count === "number" && Number.isInteger(count) && count >= 0 && count <= max;
    if (!keys.includes(key as K) || !valid) return undefined;
    if (count > 0) counts[key as K] = count;
  }
  return counts;
}
