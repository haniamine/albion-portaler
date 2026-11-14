// The route panel's form, and its translation to and from a route goal (lib/route.ts).

import {
  isEmptyGoal,
  MAX_ROUTE_LIMIT,
  type MapKind,
  type RouteGoal,
  type RouteOptions,
  type RoutePreference
} from "./route.ts";
import { BLACK_ZONE_QUALITIES, type PortalSize } from "./zone-colors.ts";

export interface RouteForm {
  // None: any map (only useful with a name, a tier or "within reach").
  kinds: MapKind[];
  tier: number | null;
  tierOrHigher: boolean;
  // Black zones "1" to "6", Roads "royal", "low"… Used when only that kind is picked.
  quality: string | null;
  // Black zones only: Q4 also finds Q5 and Q6.
  qualityOrHigher: boolean;
  name: string;
  // Lists every match within maxHops jumps instead of the nearest ones.
  reach: boolean;
  maxHops: number;
  prefer: RoutePreference;
  partySize: PortalSize;
}

export const DEFAULT_ROUTE_FORM: RouteForm = {
  kinds: [],
  tier: null,
  tierOrHigher: true,
  quality: null,
  qualityOrHigher: true,
  name: "",
  reach: false,
  maxHops: 4,
  prefer: "shortest",
  partySize: 2
};

// Quality means something only when the destinations are all black zones, or all roads.
export function qualityFamily(kinds: MapKind[]): "black" | "road" | null {
  return kinds.length === 1 && (kinds[0] === "black" || kinds[0] === "road") ? kinds[0] : null;
}

export function formToQuery(form: RouteForm): { goal: RouteGoal; options: RouteOptions } {
  const family = qualityFamily(form.kinds);
  const qualities =
    form.quality === null || family === null
      ? undefined
      : family === "black" && form.qualityOrHigher
        ? BLACK_ZONE_QUALITIES.filter((quality) => Number(quality) >= Number(form.quality))
        : [form.quality];
  const name = form.name.trim();

  return {
    goal: {
      ...(form.kinds.length ? { kinds: form.kinds } : {}),
      ...(form.tier !== null ? { tierMin: form.tier } : {}),
      ...(form.tier !== null && !form.tierOrHigher ? { tierMax: form.tier } : {}),
      ...(qualities?.length ? { qualities } : {}),
      ...(name ? { name } : {})
    },
    options: {
      ...(form.prefer === "safest" ? { prefer: "safest" as const } : {}),
      ...(form.partySize !== 2 ? { partySize: form.partySize } : {}),
      ...(form.reach ? { maxHops: form.maxHops, limit: MAX_ROUTE_LIMIT } : {})
    }
  };
}

// A form that gives this goal back (from a shared link).
export function queryToForm(goal: RouteGoal, options: RouteOptions): RouteForm {
  const kinds = goal.kinds ?? [];
  const qualities = goal.qualities ?? [];
  const lowest = [...qualities].sort()[0] ?? null;
  return {
    kinds,
    tier: goal.tierMin ?? goal.tierMax ?? null,
    tierOrHigher: goal.tierMax === undefined,
    quality: qualityFamily(kinds) ? lowest : null,
    qualityOrHigher: qualities.length !== 1,
    name: goal.name ?? "",
    reach: options.maxHops !== undefined,
    maxHops: options.maxHops ?? DEFAULT_ROUTE_FORM.maxHops,
    prefer: options.prefer ?? "shortest",
    partySize: options.partySize ?? 2
  };
}

// Whether the form asks for something: "within reach" may list every map.
export function hasRouteQuery(form: RouteForm): boolean {
  return form.reach || !isEmptyGoal(formToQuery(form).goal);
}
