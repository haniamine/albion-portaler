import type { PortalSize, Zone } from "./zone-colors";

// A row of the connections table with both maps known. The API keeps the zoneA/zoneB
// names the desktop client already reads (they are map ids).
export interface ConnectionDto {
  id: string;
  // "portal": a Roads portal. "exit": a static exit between open-world zones (all of
  // the game data's, source "game", plus any walked one).
  kind: "portal" | "exit";
  zoneA: string;
  zoneB: string;
  size: PortalSize | null;
  // Free slots when the in-game tooltip was read ("6" of 6/7); they refill over time.
  slotsLeft: number | null;
  slotsSeenAt: string | null;
  // Null for exits, which stay until removed.
  expiresAt: string | null;
  expiresKnown: boolean;
  firstSeenAt: string;
  lastSeenAt: string;
  timesSeen: number;
  source: string;
  reportedBy: string | null;
}

// A connection whose destination is not known yet ("????"): a portal counted in
// zoneId. It becomes a normal connection once the portal is hovered or walked through.
export interface UnknownPortalDto {
  id: string;
  zoneId: string;
  size: PortalSize | null;
  seenAt: string;
  expiresAt: string;
  reportedBy: string | null;
}

export interface ConnectionsResponse {
  connections: ConnectionDto[];
  unknownPortals: UnknownPortalDto[];
  // Only with ?zone: that map and the maps it leads to (portals and static exits).
  maps?: Zone[];
  serverTime: string;
}

export interface MinimapScanResponse {
  zoneId: string;
  unknownPortals: UnknownPortalDto[];
}

export interface PortalScanResponse {
  stored: number;
  skipped: number;
  connections: ConnectionDto[];
}

export interface MapChangeResponse {
  stored: boolean;
  reason?: string;
  isNew?: boolean;
  connection?: ConnectionDto;
}
