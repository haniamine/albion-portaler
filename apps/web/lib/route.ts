// Routes over the known world: static exits and open Roads portals, both walkable in
// both directions. The web page runs this in the browser; the desktop client gets the
// same routes from GET /api/route.
//
// A goal is a filter over maps; the routes go to the nearest maps that pass it.

import { matchesAll, searchTerms } from "./map-search.ts";
import type { ConnectionDto } from "./types";
import type { PortalSize, Zone } from "./zone-colors";

// What a map is as a destination. "black" leaves out black passages (tunnels between
// zones, never a destination); "city" is any town but the rests and Smuggler's Dens.
export type MapKind = "blue" | "yellow" | "red" | "black" | "road" | "rest" | "smuggler" | "city";

export const MAP_KINDS: MapKind[] = ["blue", "yellow", "red", "black", "road", "rest", "smuggler", "city"];

// "Safe zone": nowhere a player can be killed for their gear.
export const SAFE_KINDS: MapKind[] = ["blue", "yellow", "rest", "smuggler", "city"];

export const MAP_KIND_LABELS: Record<MapKind, string> = {
  blue: "Blue zone",
  yellow: "Yellow zone",
  red: "Red zone",
  black: "Black zone",
  road: "Road",
  rest: "Rest",
  smuggler: "Smuggler's Den",
  city: "City"
};

export function mapKind(zone: Zone): MapKind | null {
  switch (zone.color) {
    case "blue":
    case "yellow":
    case "red":
      return zone.color;
    case "black":
      return zone.type.startsWith("OPENPVP_BLACK") ? "black" : null;
    case "road":
    case "road-hideout":
      return "road";
    case "city":
      if (zone.type === "PLAYERCITY_BLACK_REST") return "rest";
      if (zone.type === "PLAYERCITY_BLACK_SMUGGLERSDEN") return "smuggler";
      return "city";
    default:
      return null;
  }
}

// A map passes when it passes every field given.
export interface RouteGoal {
  // Any of these kinds.
  kinds?: MapKind[];
  tierMin?: number;
  tierMax?: number;
  // Any of these: Roads "royal", "low"…, black zones "1" to "6".
  qualities?: string[];
  // Words of the map's name, as in the map search ("ce av" finds Cetitos-Avixnum).
  name?: string;
  // One map.
  zoneId?: string;
}

export type RoutePreference = "shortest" | "safest";

export interface RouteOptions {
  // "safest": as few red, black and Roads maps as possible, then as few jumps.
  prefer?: RoutePreference;
  // Players travelling together: portals known to be smaller are not used.
  partySize?: PortalSize;
  // Portals closing sooner than this are not used.
  minTimeLeftMinutes?: number;
  // How many destinations, nearest first.
  limit?: number;
  // Only destinations within this many jumps.
  maxHops?: number;
}

export const DEFAULT_MIN_TIME_LEFT_MINUTES = 10;
export const DEFAULT_ROUTE_LIMIT = 3;
export const MAX_ROUTE_LIMIT = 200;
export const MAX_HOPS = 30;

export interface RouteStep {
  zoneId: string;
  // How the map is reached from the step before (none for the start).
  via?: {
    connectionId: string;
    kind: "portal" | "exit";
    size: PortalSize | null;
    expiresAt: string | null;
    expiresKnown: boolean;
  };
}

export interface Route {
  targetId: string;
  // From the start to the target, both included.
  steps: RouteStep[];
  hops: number;
  // Red, black and Roads maps entered on the way (the target counts).
  dangerous: number;
  // When the first portal of the route closes; null when it uses static exits only.
  expiresAt: string | null;
  // False when a portal's closing time is still the 24h estimate.
  expiresKnown: boolean;
  // Uses a portal whose size nobody set: it may be too small for the party.
  unknownSize: boolean;
}

export interface RouteResponse {
  from: string;
  routes: Route[];
  serverTime: string;
}

export function isEmptyGoal(goal: RouteGoal): boolean {
  return (
    !goal.kinds?.length &&
    goal.tierMin === undefined &&
    goal.tierMax === undefined &&
    !goal.qualities?.length &&
    !goal.name?.trim() &&
    !goal.zoneId
  );
}

// Null when the goal cannot match anything yet (a name too short to search).
export function goalMatcher(goal: RouteGoal): ((zone: Zone) => boolean) | null {
  const name = goal.name?.trim();
  const terms = name ? searchTerms(name) : undefined;
  if (terms === null) return null;

  const kinds = goal.kinds?.length ? new Set(goal.kinds) : null;
  const qualities = goal.qualities?.length ? new Set(goal.qualities) : null;
  return (zone) => {
    if (goal.zoneId && zone.id !== goal.zoneId) return false;
    if (kinds) {
      const kind = mapKind(zone);
      if (!kind || !kinds.has(kind)) return false;
    }
    if (goal.tierMin !== undefined && (zone.tier ?? 0) < goal.tierMin) return false;
    if (goal.tierMax !== undefined && (zone.tier ?? 99) > goal.tierMax) return false;
    if (qualities && !(zone.quality && qualities.has(zone.quality))) return false;
    if (terms && !matchesAll(zone.name, terms)) return false;
    return true;
  };
}

// Full-loot maps: red and black zones (passages included) and the Roads.
export function isDangerous(zone: Zone | undefined, zoneId: string): boolean {
  if (!zone) return zoneId.startsWith("TNL-");
  return zone.color === "red" || zone.color === "black" || zone.color.startsWith("road");
}

interface Reached {
  cost: number;
  hops: number;
  dangerous: number;
  from: string | null;
  via: ConnectionDto | null;
}

// Smallest cost first, then by id so equal routes always come out the same.
class Queue {
  private readonly items: { cost: number; id: string }[] = [];

  get size() {
    return this.items.length;
  }

  push(cost: number, id: string) {
    const items = this.items;
    let at = items.length;
    items.push({ cost, id });
    while (at > 0) {
      const parent = (at - 1) >> 1;
      if (!before(items[at], items[parent])) break;
      [items[at], items[parent]] = [items[parent], items[at]];
      at = parent;
    }
  }

  pop() {
    const items = this.items;
    const top = items[0];
    const last = items.pop()!;
    if (items.length > 0) {
      items[0] = last;
      let at = 0;
      for (;;) {
        const left = 2 * at + 1;
        const right = left + 1;
        let next = at;
        if (left < items.length && before(items[left], items[next])) next = left;
        if (right < items.length && before(items[right], items[next])) next = right;
        if (next === at) break;
        [items[at], items[next]] = [items[next], items[at]];
        at = next;
      }
    }
    return top;
  }
}

function before(first: { cost: number; id: string }, second: { cost: number; id: string }): boolean {
  return first.cost < second.cost || (first.cost === second.cost && first.id < second.id);
}

// One of the two counts decides, the other breaks ties: "safest" counts dangerous
// maps first, "shortest" jumps first.
const MAJOR = 100_000;

export function findRoutes(input: {
  zones: ReadonlyMap<string, Zone>;
  connections: readonly ConnectionDto[];
  now: number;
  fromId: string;
  goal: RouteGoal;
  options?: RouteOptions;
}): Route[] {
  const { zones, connections, now, fromId, goal, options = {} } = input;
  const matches = goalMatcher(goal);
  if (!matches) return [];

  const safest = options.prefer === "safest";
  const limit = Math.min(Math.max(1, options.limit ?? DEFAULT_ROUTE_LIMIT), MAX_ROUTE_LIMIT);
  const maxHops = options.maxHops ?? Infinity;
  const minTimeLeftMs = (options.minTimeLeftMinutes ?? DEFAULT_MIN_TIME_LEFT_MINUTES) * 60_000;
  const partySize = options.partySize ?? 2;

  const neighbors = new Map<string, ConnectionDto[]>();
  for (const connection of connections) {
    if (connection.kind === "portal") {
      if (connection.expiresAt !== null && Date.parse(connection.expiresAt) - now < minTimeLeftMs) continue;
      if (connection.size !== null && connection.size < partySize) continue;
    }
    for (const id of [connection.zoneA, connection.zoneB]) {
      const list = neighbors.get(id);
      if (list) list.push(connection);
      else neighbors.set(id, [connection]);
    }
  }

  const reached = new Map<string, Reached>([[fromId, { cost: 0, hops: 0, dangerous: 0, from: null, via: null }]]);
  const settled = new Set<string>();
  const queue = new Queue();
  queue.push(0, fromId);
  const targets: string[] = [];

  while (queue.size > 0 && targets.length < limit) {
    const { cost, id } = queue.pop();
    const here = reached.get(id)!;
    if (settled.has(id) || cost > here.cost) continue;
    settled.add(id);

    const zone = zones.get(id);
    if (zone && matches(zone)) targets.push(id);
    if (here.hops >= maxHops) continue;

    for (const connection of neighbors.get(id) ?? []) {
      const nextId = connection.zoneA === id ? connection.zoneB : connection.zoneA;
      if (settled.has(nextId)) continue;

      const hops = here.hops + 1;
      const dangerous = here.dangerous + (isDangerous(zones.get(nextId), nextId) ? 1 : 0);
      const nextCost = safest ? dangerous * MAJOR + hops : hops * MAJOR + dangerous;
      const known = reached.get(nextId);
      if (known && known.cost <= nextCost) continue;
      reached.set(nextId, { cost: nextCost, hops, dangerous, from: id, via: connection });
      queue.push(nextCost, nextId);
    }
  }

  return targets.map((targetId) => {
    const steps: RouteStep[] = [];
    for (let id: string | null = targetId; id !== null; ) {
      const at: Reached = reached.get(id)!;
      const via = at.via;
      steps.push({
        zoneId: id,
        ...(via
          ? {
              via: {
                connectionId: via.id,
                kind: via.kind,
                size: via.size,
                expiresAt: via.expiresAt,
                expiresKnown: via.expiresKnown
              }
            }
          : {})
      });
      id = at.from;
    }
    steps.reverse();

    const portals = steps.flatMap((step) => (step.via?.kind === "portal" ? [step.via] : []));
    const closing = portals
      .filter((portal) => portal.expiresAt !== null)
      .sort((a, b) => Date.parse(a.expiresAt!) - Date.parse(b.expiresAt!))[0];
    const target = reached.get(targetId)!;
    return {
      targetId,
      steps,
      hops: target.hops,
      dangerous: target.dangerous,
      expiresAt: closing?.expiresAt ?? null,
      expiresKnown: portals.every((portal) => portal.expiresKnown),
      unknownSize: portals.some((portal) => portal.size === null)
    };
  });
}

// The query string of GET /api/route and of a shared web link, without "from".
export function routeParams(goal: RouteGoal, options: RouteOptions = {}): URLSearchParams {
  const params = new URLSearchParams();
  if (goal.kinds?.length) params.set("kinds", goal.kinds.join(","));
  if (goal.tierMin !== undefined) params.set("tierMin", String(goal.tierMin));
  if (goal.tierMax !== undefined) params.set("tierMax", String(goal.tierMax));
  if (goal.qualities?.length) params.set("qualities", goal.qualities.join(","));
  if (goal.name?.trim()) params.set("name", goal.name.trim());
  if (goal.zoneId) params.set("zone", goal.zoneId);
  if (options.prefer === "safest") params.set("prefer", "safest");
  if (options.partySize && options.partySize !== 2) params.set("party", String(options.partySize));
  if (options.minTimeLeftMinutes !== undefined) params.set("minLeft", String(options.minTimeLeftMinutes));
  if (options.limit !== undefined) params.set("limit", String(options.limit));
  if (options.maxHops !== undefined) params.set("maxHops", String(options.maxHops));
  return params;
}

// Null when a parameter is not valid.
export function readRouteParams(params: URLSearchParams): { goal: RouteGoal; options: RouteOptions } | null {
  const list = (key: string) =>
    (params.get(key) ?? "")
      .split(",")
      .map((item) => item.trim())
      .filter(Boolean);
  // Undefined when absent, null when out of range.
  const whole = (key: string, min: number, max: number) => {
    const text = params.get(key);
    if (text === null || text === "") return undefined;
    const value = Number(text);
    return Number.isInteger(value) && value >= min && value <= max ? value : null;
  };

  const kinds = list("kinds");
  const qualities = list("qualities");
  const tierMin = whole("tierMin", 1, 8);
  const tierMax = whole("tierMax", 1, 8);
  const party = whole("party", 1, 20);
  const minLeft = whole("minLeft", 0, 24 * 60);
  const limit = whole("limit", 1, MAX_ROUTE_LIMIT);
  const maxHops = whole("maxHops", 1, MAX_HOPS);
  const prefer = params.get("prefer");
  const name = params.get("name")?.trim().slice(0, 80);
  const zoneId = params.get("zone")?.trim();

  if (
    kinds.some((kind) => !MAP_KINDS.includes(kind as MapKind)) ||
    qualities.some((quality) => !/^[a-z0-9]{1,10}$/.test(quality)) ||
    [tierMin, tierMax, party, minLeft, limit, maxHops].includes(null) ||
    (party !== undefined && party !== 2 && party !== 7 && party !== 20) ||
    (prefer !== null && prefer !== "shortest" && prefer !== "safest") ||
    (zoneId !== undefined && !/^[\w@.\-]{1,120}$/.test(zoneId))
  ) {
    return null;
  }

  return {
    goal: {
      ...(kinds.length ? { kinds: kinds as MapKind[] } : {}),
      ...(tierMin !== undefined ? { tierMin: tierMin! } : {}),
      ...(tierMax !== undefined ? { tierMax: tierMax! } : {}),
      ...(qualities.length ? { qualities } : {}),
      ...(name ? { name } : {}),
      ...(zoneId ? { zoneId } : {})
    },
    options: {
      ...(prefer === "safest" ? { prefer: "safest" as const } : {}),
      ...(party !== undefined ? { partySize: party as PortalSize } : {}),
      ...(minLeft !== undefined ? { minTimeLeftMinutes: minLeft! } : {}),
      ...(limit !== undefined ? { limit: limit! } : {}),
      ...(maxHops !== undefined ? { maxHops: maxHops! } : {})
    }
  };
}
