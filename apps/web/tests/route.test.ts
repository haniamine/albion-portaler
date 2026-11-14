import assert from "node:assert/strict";
import { test } from "node:test";
import { findRoutes, readRouteParams, routeParams, SAFE_KINDS, type RouteGoal, type RouteOptions } from "../lib/route.ts";
import { DEFAULT_ROUTE_FORM, formToQuery, hasRouteQuery, queryToForm, type RouteForm } from "../lib/route-form.ts";
import type { ConnectionDto } from "../lib/types";
import type { PortalSize, Zone, ZoneColor } from "../lib/zone-colors";

const NOW = Date.parse("2026-11-12T12:00:00Z");
const HOUR = 3_600_000;

function zone(id: string, color: ZoneColor, type: string, extra: Partial<Zone> = {}): Zone {
  return { id, name: id, type, color, ...extra };
}

// A small world:
//
//   BLUE ─ YELLOW ─ RED ─ BLACK2 ─ PASSAGE ─ BLACK5 ─ DEN
//            ║                                 ║
//            ╚═══════ ROAD-A ═══ ROAD-B ═══════╝        REST, CITY (linked by tests)
//
// Single lines are static exits, double lines Roads portals (5h, 2h and 8h left).
const ZONES = new Map(
  [
    zone("BLUE", "blue", "SAFEAREA", { tier: 3 }),
    zone("YELLOW", "yellow", "OPENPVP_YELLOW", { tier: 5 }),
    zone("RED", "red", "OPENPVP_RED", { tier: 6 }),
    zone("BLACK2", "black", "OPENPVP_BLACK_2", { tier: 6, quality: "2" }),
    zone("PASSAGE", "black", "PASSAGE_BLACK", { tier: 6 }),
    zone("BLACK5", "black", "OPENPVP_BLACK_5", { tier: 8, quality: "5", name: "Deepwood Gorge" }),
    zone("DEN", "city", "PLAYERCITY_BLACK_SMUGGLERSDEN", { name: "Smuggler's Den" }),
    zone("REST", "city", "PLAYERCITY_BLACK_REST", { name: "Arthur's Rest" }),
    zone("CITY", "city", "PLAYERCITY_SAFEAREA_01", { name: "Martlock" }),
    zone("ROAD-A", "road", "TUNNEL_LOW", { tier: 4, quality: "low", name: "Qiitun-Ataklim" }),
    zone("ROAD-B", "road", "TUNNEL_DEEP", { tier: 8, quality: "deep", deep: true, name: "Cetitos-Avixnum" })
  ].map((item) => [item.id, item])
);

function exit(zoneA: string, zoneB: string): ConnectionDto {
  return {
    id: `${zoneA}|${zoneB}`,
    kind: "exit",
    zoneA,
    zoneB,
    size: null,
    slotsLeft: null,
    slotsSeenAt: null,
    expiresAt: null,
    expiresKnown: false,
    firstSeenAt: new Date(NOW).toISOString(),
    lastSeenAt: new Date(NOW).toISOString(),
    timesSeen: 0,
    source: "game",
    reportedBy: null
  };
}

function portal(zoneA: string, zoneB: string, hoursLeft: number, size: PortalSize | null = 7, expiresKnown = true): ConnectionDto {
  return {
    ...exit(zoneA, zoneB),
    kind: "portal",
    size,
    expiresAt: new Date(NOW + hoursLeft * HOUR).toISOString(),
    expiresKnown,
    source: "client"
  };
}

const EXITS = [
  exit("BLUE", "YELLOW"),
  exit("YELLOW", "RED"),
  exit("RED", "BLACK2"),
  exit("BLACK2", "PASSAGE"),
  exit("PASSAGE", "BLACK5"),
  exit("BLACK5", "DEN")
];
const PORTALS = [portal("YELLOW", "ROAD-A", 5), portal("ROAD-A", "ROAD-B", 2), portal("ROAD-B", "BLACK5", 8)];

function routes(fromId: string, goal: RouteGoal, options?: RouteOptions, connections = [...EXITS, ...PORTALS]) {
  return findRoutes({ zones: ZONES, connections, now: NOW, fromId, goal, options });
}

const path = (route: { steps: { zoneId: string }[] }) => route.steps.map((step) => step.zoneId).join(" > ");

test("goes to the nearest map that matches, then the next ones", () => {
  const found = routes("BLACK2", { kinds: SAFE_KINDS });
  assert.deepEqual(
    found.map((route) => [route.targetId, route.hops]),
    [
      ["YELLOW", 2],
      ["BLUE", 3],
      ["DEN", 3]
    ]
  );
  assert.equal(path(found[0]), "BLACK2 > RED > YELLOW");
  assert.equal(found[0].expiresAt, null);
});

test("a map that already matches is the first destination, with no jump", () => {
  const found = routes("YELLOW", { kinds: ["yellow", "blue"] });
  assert.deepEqual(
    found.map((route) => [route.targetId, route.hops]),
    [
      ["YELLOW", 0],
      ["BLUE", 1]
    ]
  );
  assert.deepEqual(found[0].steps, [{ zoneId: "YELLOW" }]);
});

test("portals shorten the way, and the route is valid until the first one closes", () => {
  const [route] = routes("YELLOW", { kinds: ["black"], qualities: ["5", "6"] });
  assert.equal(path(route), "YELLOW > ROAD-A > ROAD-B > BLACK5");
  assert.equal(route.hops, 3);
  assert.equal(route.dangerous, 3);
  assert.equal(route.expiresAt, new Date(NOW + 2 * HOUR).toISOString());
  assert.equal(route.expiresKnown, true);
  assert.deepEqual(route.steps[1].via, {
    connectionId: "YELLOW|ROAD-A",
    kind: "portal",
    size: 7,
    expiresAt: new Date(NOW + 5 * HOUR).toISOString(),
    expiresKnown: true
  });
});

test("closed portals and portals about to close are not used", () => {
  const closing = [portal("YELLOW", "ROAD-A", 5), portal("ROAD-A", "ROAD-B", 0.1), portal("ROAD-B", "BLACK5", 8)];
  const [route] = routes("YELLOW", { zoneId: "BLACK5" }, undefined, [...EXITS, ...closing]);
  assert.equal(path(route), "YELLOW > RED > BLACK2 > PASSAGE > BLACK5");

  const [hurried] = routes("YELLOW", { zoneId: "BLACK5" }, { minTimeLeftMinutes: 1 }, [...EXITS, ...closing]);
  assert.equal(path(hurried), "YELLOW > ROAD-A > ROAD-B > BLACK5");

  const closed = [portal("YELLOW", "ROAD-A", -1), portal("ROAD-A", "ROAD-B", 2)];
  assert.deepEqual(routes("YELLOW", { zoneId: "ROAD-B" }, { minTimeLeftMinutes: 0 }, [...EXITS, ...closed]), []);
});

test("portals too small for the party are not used; unknown sizes are, with a warning", () => {
  const small = [portal("YELLOW", "ROAD-A", 5, 2), portal("ROAD-A", "ROAD-B", 2), portal("ROAD-B", "BLACK5", 8)];
  const [solo] = routes("YELLOW", { zoneId: "ROAD-B" }, undefined, [...EXITS, ...small]);
  assert.equal(path(solo), "YELLOW > ROAD-A > ROAD-B");
  assert.equal(solo.unknownSize, false);

  const [party] = routes("YELLOW", { zoneId: "ROAD-B" }, { partySize: 7 }, [...EXITS, ...small]);
  assert.equal(path(party), "YELLOW > RED > BLACK2 > PASSAGE > BLACK5 > ROAD-B");
  assert.deepEqual(routes("YELLOW", { zoneId: "ROAD-B" }, { partySize: 20 }, [...EXITS, ...small]), []);

  const unknown = [portal("YELLOW", "ROAD-A", 5, null, false), portal("ROAD-A", "ROAD-B", 2), portal("ROAD-B", "BLACK5", 8)];
  const [flagged] = routes("YELLOW", { zoneId: "ROAD-B" }, { partySize: 7 }, [...EXITS, ...unknown]);
  assert.equal(path(flagged), "YELLOW > ROAD-A > ROAD-B");
  assert.equal(flagged.unknownSize, true);
  assert.equal(flagged.expiresKnown, false);
});

test("the safest route crosses as few red, black and Roads maps as possible", () => {
  // REST is one black zone away from BLUE, or a longer safe walk around.
  const world = [...EXITS, exit("BLUE", "BLACK2"), exit("BLACK2", "REST"), exit("BLUE", "CITY"), exit("CITY", "DEN"), exit("DEN", "REST")];
  const [shortest] = routes("YELLOW", { kinds: ["rest"] }, undefined, world);
  assert.equal(path(shortest), "YELLOW > BLUE > BLACK2 > REST");
  assert.equal(shortest.dangerous, 1);

  const [safest] = routes("YELLOW", { kinds: ["rest"] }, { prefer: "safest" }, world);
  assert.equal(path(safest), "YELLOW > BLUE > CITY > DEN > REST");
  assert.equal(safest.dangerous, 0);

  // Same number of jumps: the shortest route takes the less dangerous one.
  const tie = [exit("YELLOW", "RED"), exit("YELLOW", "BLUE"), exit("RED", "REST"), exit("BLUE", "REST")];
  const [calm] = routes("YELLOW", { kinds: ["rest"] }, undefined, tie);
  assert.equal(path(calm), "YELLOW > BLUE > REST");
});

test("tier, quality and name filter the destinations", () => {
  assert.deepEqual(
    routes("BLUE", { kinds: ["black"], tierMin: 8 }).map((route) => route.targetId),
    ["BLACK5"]
  );
  assert.deepEqual(
    routes("BLUE", { kinds: ["road"], tierMin: 8, tierMax: 8 }).map((route) => route.targetId),
    ["ROAD-B"]
  );
  assert.deepEqual(
    routes("BLUE", { kinds: ["road"], qualities: ["low"] }).map((route) => route.targetId),
    ["ROAD-A"]
  );
  // Black passages are on the way, never a destination.
  assert.deepEqual(
    routes("BLUE", { kinds: ["black"] }, { limit: 10 }).map((route) => route.targetId),
    ["BLACK2", "BLACK5"]
  );
  // Words in any order, as in the map search; too short a name finds nothing.
  assert.deepEqual(
    routes("BLUE", { name: "av ce" }).map((route) => route.targetId),
    ["ROAD-B"]
  );
  assert.deepEqual(routes("BLUE", { name: "ce" }), []);
});

test("within reach: every match up to a number of jumps, nearest first", () => {
  const near = routes("RED", {}, { maxHops: 1, limit: 50 });
  assert.deepEqual(
    near.map((route) => [route.targetId, route.hops]),
    [
      ["RED", 0],
      ["YELLOW", 1],
      ["BLACK2", 1]
    ]
  );

  const dangerous = routes("RED", { kinds: ["black", "road"] }, { maxHops: 2, limit: 50 });
  assert.deepEqual(
    dangerous.map((route) => route.targetId),
    ["BLACK2", "ROAD-A"]
  );
});

test("a start that leads nowhere, or is unknown, gives no route", () => {
  assert.deepEqual(routes("REST", { kinds: ["blue"] }), []);
  assert.deepEqual(routes("NOWHERE", { kinds: ["blue"] }), []);
});

test("the query string keeps the goal and the options", () => {
  const goal: RouteGoal = { kinds: ["black", "road"], tierMin: 6, tierMax: 8, qualities: ["5", "6"], name: "qii at", zoneId: "TNL-168" };
  const options: RouteOptions = { prefer: "safest", partySize: 7, minTimeLeftMinutes: 30, limit: 5, maxHops: 4 };
  assert.deepEqual(readRouteParams(routeParams(goal, options)), { goal, options });
  assert.deepEqual(readRouteParams(routeParams({ kinds: ["blue"] })), { goal: { kinds: ["blue"] }, options: {} });

  for (const bad of ["kinds=purple", "tierMin=9", "party=3", "prefer=fastest", "maxHops=0", "limit=abc", "zone=a b"]) {
    assert.equal(readRouteParams(new URLSearchParams(bad)), null, bad);
  }
});

test("the route panel's form gives a goal, and a shared link gives the form back", () => {
  const forms: RouteForm[] = [
    { ...DEFAULT_ROUTE_FORM, kinds: [...SAFE_KINDS] },
    { ...DEFAULT_ROUTE_FORM, kinds: ["black"], tier: 7, quality: "4", prefer: "safest", partySize: 7 },
    { ...DEFAULT_ROUTE_FORM, kinds: ["black"], tier: 8, tierOrHigher: false, quality: "5", qualityOrHigher: false },
    { ...DEFAULT_ROUTE_FORM, kinds: ["road"], quality: "deep", qualityOrHigher: false, reach: true, maxHops: 6 },
    { ...DEFAULT_ROUTE_FORM, name: "qii at", partySize: 20 }
  ];
  for (const form of forms) {
    const { goal, options } = formToQuery(form);
    const read = readRouteParams(routeParams(goal, options));
    assert.ok(read);
    assert.deepEqual(queryToForm(read.goal, read.options), form);
  }

  assert.deepEqual(formToQuery(forms[1]).goal, { kinds: ["black"], tierMin: 7, qualities: ["4", "5", "6"] });
  assert.deepEqual(formToQuery(forms[2]).goal, { kinds: ["black"], tierMin: 8, tierMax: 8, qualities: ["5"] });
  assert.deepEqual(formToQuery(forms[3]).options, { maxHops: 6, limit: 200 });
  // A quality only filters when every destination is a black zone, or every one a road.
  assert.deepEqual(formToQuery({ ...DEFAULT_ROUTE_FORM, kinds: ["black", "red"], quality: "4" }).goal, { kinds: ["black", "red"] });

  assert.equal(hasRouteQuery(DEFAULT_ROUTE_FORM), false);
  assert.equal(hasRouteQuery({ ...DEFAULT_ROUTE_FORM, reach: true }), true);
  assert.equal(hasRouteQuery({ ...DEFAULT_ROUTE_FORM, kinds: ["blue"] }), true);
});
