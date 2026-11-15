import type { ConnectionDto } from "./types";

export const EXPIRING_SOON_MS = 60 * 60 * 1000;

export function formatDuration(ms: number): string {
  if (ms <= 0) return "closed";
  const totalMinutes = Math.floor(ms / 60_000);
  const hours = Math.floor(totalMinutes / 60);
  const minutes = totalMinutes % 60;
  return hours > 0 ? `${hours}h ${String(minutes).padStart(2, "0")}m` : `${minutes}m`;
}

// Exits never close.
export function timeLeftMs(connection: ConnectionDto, now: number): number {
  return connection.expiresAt === null ? Infinity : Date.parse(connection.expiresAt) - now;
}

// Estimated expiries are an upper bound (first sighting + 24h), shown as "≤ 21h".
export function formatTimeLeft(connection: ConnectionDto, now: number): string {
  if (connection.expiresAt === null) return "exit";
  const ms = timeLeftMs(connection, now);
  if (connection.expiresKnown || ms <= 0) return formatDuration(ms);
  return `≤ ${Math.ceil(ms / 3_600_000)}h`;
}

// "6/7" once free slots were read from the in-game tooltip, else the size ("7" or "?").
export function formatSlots(connection: ConnectionDto): string {
  const size = connection.size ?? "?";
  return connection.slotsLeft !== null ? `${connection.slotsLeft}/${size}` : String(size);
}

export function formatAgo(iso: string, now: number): string {
  const minutes = Math.floor((now - Date.parse(iso)) / 60_000);
  if (minutes < 1) return "just now";
  if (minutes < 60) return `${minutes}m ago`;
  if (minutes < 48 * 60) return `${Math.floor(minutes / 60)}h ago`;
  return `${Math.floor(minutes / (24 * 60))}d ago`;
}

// Accepts what players type after hovering a portal: "3:12", "3h12", "3h 12m", "45m", "192".
export function parseTimeLeft(input: string): number | null {
  const text = input.toLowerCase().replace(/\s+/g, "");
  let match: RegExpExecArray | null;
  let total: number;

  if ((match = /^(\d{1,2}):(\d{2})$/.exec(text))) {
    total = Number(match[1]) * 60 + Number(match[2]);
  } else if ((match = /^(\d{1,2})h(?:(\d{1,2})m?)?$/.exec(text))) {
    total = Number(match[1]) * 60 + Number(match[2] ?? 0);
  } else if ((match = /^(\d{1,4})m?$/.exec(text))) {
    total = Number(match[1]);
  } else {
    return null;
  }

  return total >= 1 && total <= 24 * 60 ? total : null;
}
