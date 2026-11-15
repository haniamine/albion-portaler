import type { ConnectionDto, ConnectionsResponse } from "./types";
import type { ContentField, PortalSize, Zone, ZoneContents } from "./zone-colors";

// Null resets a field to the game data.
export type MapChanges = { [K in ContentField]?: ZoneContents[K] | null };

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    cache: "no-store",
    headers: { "Content-Type": "application/json", ...init?.headers }
  });

  // Only the site access key answers 401 (a signed-in player always passes it).
  if (response.status === 401) {
    window.location.assign(`/access?next=${encodeURIComponent(window.location.pathname)}`);
    throw new Error("Access key required.");
  }

  const data = (await response.json().catch(() => ({}))) as T & { error?: string };
  if (!response.ok) throw new Error(data.error ?? `Request failed (HTTP ${response.status}).`);
  return data;
}

export const api = {
  maps: () => request<{ maps: Zone[] }>("/api/maps"),

  connections: () => request<ConnectionsResponse>("/api/connections"),

  updateConnection: (id: string, body: { size?: PortalSize | null; timeLeftMinutes?: number }) =>
    request<{ connection: ConnectionDto }>(`/api/connections/${id}`, { method: "PATCH", body: JSON.stringify(body) }),

  deleteConnection: (id: string) => request<{ ok: true }>(`/api/connections/${id}`, { method: "DELETE" }),

  deleteUnknownPortal: (id: string) => request<{ ok: true }>(`/api/unknown-portals/${id}`, { method: "DELETE" }),

  updateMap: (mapId: string, body: MapChanges) =>
    request<{ map: Zone }>(`/api/maps/${encodeURIComponent(mapId)}`, { method: "PATCH", body: JSON.stringify(body) })
};
