// Client-safe zone and portal styling shared by the graph, panels and legend.

export type ZoneColor = "road" | "road-hideout" | "black" | "red" | "yellow" | "blue" | "city" | "other";

// Roads map quality, from the TUNNEL_* zone type.
export type RoadQuality = "royal" | "low" | "medium" | "high" | "deep" | "hideout";

export const ROAD_QUALITIES: RoadQuality[] = ["royal", "low", "medium", "high", "deep", "hideout"];

// Black zone quality, Q1 to Q6: the number of the OPENPVP_BLACK_* zone type (players can correct it).
export type BlackZoneQuality = "1" | "2" | "3" | "4" | "5" | "6";

export const BLACK_ZONE_QUALITIES: BlackZoneQuality[] = ["1", "2", "3", "4", "5", "6"];

export type ZoneQuality = RoadQuality | BlackZoneQuality;

export const ZONE_QUALITIES: ZoneQuality[] = [...ROAD_QUALITIES, ...BLACK_ZONE_QUALITIES];

// Gathering resources as named in the game data (ROCK is stone).
export type ResourceType = "FIBER" | "HIDE" | "ORE" | "ROCK" | "WOOD";

export const RESOURCE_TYPES: ResourceType[] = ["FIBER", "HIDE", "ORE", "ROCK", "WOOD"];

export interface ZoneResource {
  type: ResourceType;
  tier: number;
  count: number;
}

// Dungeon entrances on the map.
export type DenKind = "solo" | "group" | "elite";

export const DEN_KINDS: DenKind[] = ["solo", "group", "elite"];

export type ZoneDens = Partial<Record<DenKind, number>>;

// Roads chests as albionmaps.com.br lists them.
export type ChestRarity = "common" | "rare" | "smallGold" | "largeGold";

export const CHEST_RARITIES: ChestRarity[] = ["common", "rare", "smallGold", "largeGold"];

export const CHEST_LABELS: Record<ChestRarity, string> = {
  common: "common",
  rare: "rare",
  smallGold: "small gold",
  largeGold: "large gold"
};

export type ZoneChests = Partial<Record<ChestRarity, number>>;

// Large gathering spots by resource.
export type ZoneGathering = Partial<Record<ResourceType, number>>;

// Id of a map known only by name (from albionmaps.com.br) until the game data lists it.
export const NAME_ONLY_PREFIX = "@NAME@";

// Fixed contents of a map: game data from zones.json, possibly corrected by players.
export interface ZoneContents {
  tier?: number;
  quality?: ZoneQuality;
  resources?: ZoneResource[];
  dens?: ZoneDens;
  chests?: ZoneChests;
  gathering?: ZoneGathering;
}

export const CONTENT_FIELDS = ["tier", "quality", "resources", "dens", "chests", "gathering"] as const;

export type ContentField = (typeof CONTENT_FIELDS)[number];

// A row of the maps table (/api/maps), or an entry of data/zones.json.
export interface Zone extends ZoneContents {
  id: string;
  name: string;
  type: string;
  color: ZoneColor;
  deep?: boolean;
  exits?: string[];
  // Position on the in-game world map, [x, y] with y pointing north (open world only).
  pos?: [number, number];
  // Contents a player changed, and who changed them last.
  edited?: ContentField[];
  albionmapsSlug?: string;
  updatedBy?: string | null;
  updatedAt?: string;
}

export type PortalSize = 2 | 7 | 20;

export const PORTAL_SIZES: PortalSize[] = [2, 7, 20];

export const ZONE_STYLES: Record<ZoneColor, { label: string; fill: string; border: string }> = {
  road: { label: "Road", fill: "#14b8a6", border: "#5eead4" },
  "road-hideout": { label: "Road (hideout)", fill: "#0d9488", border: "#99f6e4" },
  black: { label: "Black zone", fill: "#1c1a2b", border: "#a1a1aa" },
  red: { label: "Red zone", fill: "#ef4444", border: "#fca5a5" },
  yellow: { label: "Yellow zone", fill: "#f59e0b", border: "#fcd34d" },
  blue: { label: "Blue zone", fill: "#3b82f6", border: "#93c5fd" },
  city: { label: "City", fill: "#e2e8f0", border: "#f8fafc" },
  other: { label: "Other", fill: "#64748b", border: "#94a3b8" }
};

// In-game portal colors: green (2), blue (7), gold (20).
export const SIZE_COLORS: Record<PortalSize | "unknown", string> = {
  2: "#22c55e",
  7: "#38bdf8",
  20: "#facc15",
  unknown: "#64748b"
};

export function sizeColor(size: PortalSize | null): string {
  return size ? SIZE_COLORS[size] : SIZE_COLORS.unknown;
}

export function zoneStyle(zone: Zone | undefined) {
  const style = ZONE_STYLES[zone?.color ?? "other"];
  return zone?.deep ? { ...style, fill: "#0f766e" } : style;
}

// Black zones have a quality Q1 to Q6; black passages (PASSAGE_BLACK tunnels) do not.
export function hasBlackZoneQuality(zone: Zone | undefined): boolean {
  return zone?.color === "black" && zone.type.startsWith("OPENPVP_BLACK");
}

// "T6", or "T6 Q3" on black zones ("T6 Q?" when the quality is not known).
export function tierLabel(zone: Zone | undefined): string | null {
  if (!zone?.tier) return null;
  return hasBlackZoneQuality(zone) ? `T${zone.tier} Q${zone.quality ?? "?"}` : `T${zone.tier}`;
}

export function zoneSubtitle(zone: Zone | undefined, zoneId: string): string {
  if (!zone) return zoneId;
  const parts = [ZONE_STYLES[zone.color].label];
  if (zone.deep) parts.push("deep");
  const tier = tierLabel(zone);
  if (tier) parts.push(tier);
  return parts.join(" · ");
}
