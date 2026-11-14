"use client";

import cytoscape, { type Core, type ElementDefinition, type EventObject } from "cytoscape";
import fcose, { type FcoseLayoutOptions } from "cytoscape-fcose";
import { useEffect, useRef } from "react";
import { EXPIRING_SOON_MS, formatSlots, formatTimeLeft, timeLeftMs } from "@/lib/format";
import type { ConnectionDto, UnknownPortalDto } from "@/lib/types";
import { sizeColor, tierLabel, zoneStyle, type Zone } from "@/lib/zone-colors";

export type Selection =
  | { kind: "zone"; id: string }
  | { kind: "connection"; id: string }
  | { kind: "unknown"; id: string }
  | null;

// The route shown by the route panel: its maps in order, and the exits and portals between them.
export interface GraphRoute {
  zoneIds: string[];
  connectionIds: string[];
}

// Each "????" portal gets its own placeholder dot next to the map it was seen in.
const unknownNodeId = (portal: UnknownPortalDto) => `unknown:${portal.id}`;

interface PortalGraphProps {
  zones: Map<string, Zone>;
  connections: ConnectionDto[];
  unknownPortals: UnknownPortalDto[];
  now: number;
  selection: Selection;
  homeZoneId: string | null;
  focus: { zoneId: string; nonce: number } | null;
  route: GraphRoute | null;
  onSelect: (selection: Selection) => void;
}

let fcoseRegistered = false;

// Zoomed out over the whole world, dots and lines would shrink to nothing: they grow
// with this factor (1 at normal zoom, up to 4), set from the zoom level.
let zoomBoost = 1;
const boosted = (size: number) => () => size * zoomBoost;

function boostFor(zoom: number): number {
  return Math.min(4, Math.max(1, 0.45 / zoom));
}

const GRAPH_STYLE: cytoscape.StylesheetJson = [
  {
    selector: "node",
    style: {
      width: boosted(16),
      height: boosted(16),
      "background-color": "data(fill)",
      "border-color": "data(border)",
      "border-width": 2,
      label: "data(label)",
      color: "#dbe7f5",
      "font-size": 12,
      "font-family": "Segoe UI, ui-sans-serif, system-ui, sans-serif",
      "text-valign": "bottom",
      "text-margin-y": 5,
      "text-wrap": "wrap",
      "text-max-width": "140px",
      "text-outline-color": "#070d18",
      "text-outline-width": 2,
      // Names hide when zoomed out over the whole world, where they would only overlap.
      "min-zoomed-font-size": 7,
      "overlay-opacity": 0
    }
  },
  { selector: "node.road-hideout", style: { "border-style": "double", "border-width": 4 } },
  // City, rest and portal town names stay readable over the whole world to find your way.
  { selector: "node.city.world", style: { "font-size": () => 12 * Math.max(1, zoomBoost * 1.7), "font-weight": "bold" } },
  { selector: "node.home", style: { width: 22, height: 22, "border-color": "#c084fc", "border-width": 4 } },
  { selector: "node:selected", style: { "border-color": "#ffffff", "border-width": 3 } },
  {
    selector: "edge",
    style: {
      width: (edge: cytoscape.EdgeSingular) => (edge.data("width") as number) * zoomBoost,
      "line-color": "data(color)",
      "curve-style": "bezier",
      label: "data(label)",
      color: "#cbd5e1",
      "font-size": 11,
      "text-background-color": "#070d18",
      "text-background-opacity": 0.85,
      "text-background-padding": "2px",
      "text-background-shape": "roundrectangle",
      "min-zoomed-font-size": 7,
      "overlay-opacity": 0
    }
  },
  { selector: "node.unknown", style: { width: 12, height: 12, "border-style": "dashed", color: "#94a3b8" } },
  { selector: "edge.estimated", style: { "line-style": "dashed", "line-dash-pattern": [7, 4] } },
  { selector: "edge.expiring", style: { color: "#fca5a5" } },
  { selector: "edge:selected", style: { "underlay-color": "#ffffff", "underlay-opacity": 0.2, "underlay-padding": 5 } },
  { selector: ".faded", style: { opacity: 0.15 } },
  // The route glows in the brand color and stays bright when the rest is faded.
  {
    selector: "edge.route",
    style: { "underlay-color": "#2dd4bf", "underlay-opacity": 0.55, "underlay-padding": boosted(4), "z-index": 10, opacity: 1 }
  },
  {
    selector: "node.route",
    style: { "underlay-color": "#2dd4bf", "underlay-opacity": 0.3, "underlay-padding": boosted(5), "z-index": 10, opacity: 1 }
  },
  { selector: "node.route-end", style: { "underlay-opacity": 0.65, "underlay-padding": boosted(9) } }
];

const LAYOUT_BASE = {
  name: "fcose",
  padding: 60,
  nodeDimensionsIncludeLabels: true,
  idealEdgeLength: 110,
  nodeRepulsion: 8000,
  nodeSeparation: 80
} satisfies FcoseLayoutOptions;

// Open-world maps sit where they are on the in-game world map (y points north there,
// down on screen). Zones are about 16 world units apart, so ~150px.
const WORLD_SCALE = 9;
// Groups of roads linked to no open-world map go to the right of the world.
const DETACHED_GAP = 500;

function worldPosition(zone: Zone | undefined): { x: number; y: number } | undefined {
  return zone?.pos ? { x: zone.pos[0] * WORLD_SCALE, y: -zone.pos[1] * WORLD_SCALE } : undefined;
}

function runFcose(eles: cytoscape.Collection, options: FcoseLayoutOptions, onStop?: () => void) {
  const layout = eles.layout(options as unknown as cytoscape.LayoutOptions);
  if (onStop) layout.one("layoutstop", onStop);
  layout.run();
}

// Only the maps without a world position (roads, passages, interiors, "????") are laid
// out: next to their open-world neighbors, which stay fixed, or apart when they have none.
function runLayout(cy: Core, initial: boolean) {
  const world = cy.nodes(".world");
  const free = cy.nodes().not(".world");
  const fitAll = () => {
    if (initial) cy.fit(undefined, 60);
  };
  if (free.empty()) {
    fitAll();
    return;
  }

  // fcose only keeps existing positions in "proof" quality.
  const mode: FcoseLayoutOptions = initial
    ? { ...LAYOUT_BASE, quality: "default", randomize: true, animate: false, fit: false }
    : { ...LAYOUT_BASE, quality: "proof", randomize: false, animate: true, animationDuration: 450, fit: false };

  // Groups of free maps linked to each other, then sorted by whether they touch the world.
  const freeEdges = free.connectedEdges().filter((edge) => !edge.source().hasClass("world") && !edge.target().hasClass("world"));
  let anchored = cy.collection();
  let detached = cy.collection();
  free.union(freeEdges).components().forEach((component) => {
    const nodes = component.nodes();
    if (nodes.neighborhood(".world").nonempty()) anchored = anchored.union(nodes);
    else detached = detached.union(nodes);
  });

  if (anchored.nonempty()) {
    const anchors = anchored.neighborhood(".world").nodes();
    runFcose(anchored.union(anchors).union(anchored.connectedEdges()), {
      ...mode,
      packComponents: false,
      fixedNodeConstraint: anchors.map((node) => ({ nodeId: node.id(), position: { ...node.position() } }))
    });
  }

  if (detached.empty()) {
    fitAll();
    return;
  }

  runFcose(detached.union(detached.connectedEdges()), { ...mode, animate: false }, () => {
    // Clear of the world map, top-aligned with it.
    const box = detached.boundingBox();
    const worldBox = world.nonempty() ? world.boundingBox() : null;
    if (worldBox && (initial || box.x1 < worldBox.x2)) {
      detached.shift({ x: worldBox.x2 + DETACHED_GAP - box.x1, y: worldBox.y1 - box.y1 });
    }
    fitAll();
  });
}

function buildElements(
  zones: Map<string, Zone>,
  connections: ConnectionDto[],
  unknownPortals: UnknownPortalDto[],
  now: number,
  homeZoneId: string | null
): { nodes: ElementDefinition[]; edges: ElementDefinition[] } {
  const zoneIds = new Set<string>();
  for (const connection of connections) {
    zoneIds.add(connection.zoneA);
    zoneIds.add(connection.zoneB);
  }
  for (const portal of unknownPortals) zoneIds.add(portal.zoneId);
  if (homeZoneId) zoneIds.add(homeZoneId);

  const nodes = [...zoneIds].map((id): ElementDefinition => {
    const zone = zones.get(id);
    const style = zoneStyle(zone);
    const tier = tierLabel(zone);
    const label = zone ? (tier ? `${zone.name}\n${tier}` : zone.name) : id;
    const position = worldPosition(zone);
    return {
      group: "nodes",
      data: { id, label, fill: style.fill, border: style.border },
      classes: [zone?.color ?? "other", position ? "world" : "", id === homeZoneId ? "home" : ""].join(" "),
      ...(position ? { position, locked: true } : {})
    };
  });

  const edges = connections.map((connection): ElementDefinition => {
    if (connection.kind === "exit") {
      return {
        group: "edges",
        data: { id: connection.id, source: connection.zoneA, target: connection.zoneB, label: "", color: "#64748b", width: 1.5 },
        classes: "exit"
      };
    }

    const classes = [];
    if (!connection.expiresKnown) classes.push("estimated");
    if (timeLeftMs(connection, now) < EXPIRING_SOON_MS) classes.push("expiring");

    return {
      group: "edges",
      data: {
        id: connection.id,
        source: connection.zoneA,
        target: connection.zoneB,
        label: `${formatSlots(connection)} · ${formatTimeLeft(connection, now)}`,
        color: sizeColor(connection.size),
        width: connection.size === 20 ? 5 : connection.size === 7 ? 3.5 : 2.5
      },
      classes: classes.join(" ")
    };
  });

  for (const portal of unknownPortals) {
    nodes.push({
      group: "nodes",
      data: { id: unknownNodeId(portal), unknownId: portal.id, label: "????", fill: "#1e293b", border: "#94a3b8" },
      classes: "unknown"
    });
    edges.push({
      group: "edges",
      data: {
        id: portal.id,
        unknownId: portal.id,
        source: portal.zoneId,
        target: unknownNodeId(portal),
        label: "",
        color: sizeColor(portal.size),
        width: 2
      },
      classes: "estimated"
    });
  }

  return { nodes, edges };
}

// New dots start next to a neighbor that is already placed, so the incremental
// layout only nudges the graph instead of reshuffling it.
function initialPosition(cy: Core, nodeId: string, connections: ConnectionDto[], unknownPortals: UnknownPortalDto[]) {
  const jitter = () => (Math.random() - 0.5) * 120;
  const unknown = unknownPortals.find((portal) => unknownNodeId(portal) === nodeId);
  const owner = unknown ? cy.getElementById(unknown.zoneId) : null;
  if (owner?.nonempty()) {
    const position = owner.position();
    return { x: position.x + jitter() / 2, y: position.y + jitter() / 2 };
  }

  const zoneId = nodeId;
  for (const connection of connections) {
    const otherId = connection.zoneA === zoneId ? connection.zoneB : connection.zoneB === zoneId ? connection.zoneA : null;
    const neighbor = otherId ? cy.getElementById(otherId) : null;
    if (neighbor?.nonempty()) {
      const position = neighbor.position();
      return { x: position.x + jitter(), y: position.y + jitter() };
    }
  }

  const extent = cy.extent();
  return { x: (extent.x1 + extent.x2) / 2 + jitter(), y: (extent.y1 + extent.y2) / 2 + jitter() };
}

export default function PortalGraph({
  zones,
  connections,
  unknownPortals,
  now,
  selection,
  homeZoneId,
  focus,
  route,
  onSelect
}: PortalGraphProps) {
  const containerRef = useRef<HTMLDivElement>(null);
  const cyRef = useRef<Core | null>(null);
  const onSelectRef = useRef(onSelect);
  onSelectRef.current = onSelect;

  useEffect(() => {
    if (!containerRef.current) return;
    if (!fcoseRegistered) {
      cytoscape.use(fcose);
      fcoseRegistered = true;
    }

    const cy = cytoscape({
      container: containerRef.current,
      style: GRAPH_STYLE,
      // The whole world map fits at about 0.1.
      minZoom: 0.04,
      maxZoom: 2.5,
      boxSelectionEnabled: false
    });

    let boostFrame = 0;
    cy.on("zoom", () => {
      if (boostFrame) return;
      boostFrame = requestAnimationFrame(() => {
        boostFrame = 0;
        const next = boostFor(cy.zoom());
        if (Math.abs(next - zoomBoost) < 0.05) return;
        zoomBoost = next;
        cy.style().update();
      });
    });

    cy.on("tap", (event: EventObject) => {
      const target = event.target;
      if (target === cy) onSelectRef.current(null);
      else if (target.data("unknownId")) onSelectRef.current({ kind: "unknown", id: target.data("unknownId") });
      else if (target.isNode()) onSelectRef.current({ kind: "zone", id: target.id() });
      else if (target.isEdge()) onSelectRef.current({ kind: "connection", id: target.id() });
    });

    const resizeObserver = new ResizeObserver(() => cy.resize());
    resizeObserver.observe(containerRef.current);
    cyRef.current = cy;

    return () => {
      cancelAnimationFrame(boostFrame);
      resizeObserver.disconnect();
      cy.destroy();
      cyRef.current = null;
    };
  }, []);

  useEffect(() => {
    const cy = cyRef.current;
    // Without the maps there are no world positions yet, and the whole world would be
    // laid out at random.
    if (!cy || zones.size === 0) return;

    const { nodes, edges } = buildElements(zones, connections, unknownPortals, now, homeZoneId);
    const wanted = new Set([...nodes, ...edges].map((element) => element.data.id));
    const wasEmpty = cy.nodes().empty();
    let structureChanged = false;

    cy.batch(() => {
      const stale = cy.elements().filter((element) => !wanted.has(element.id()));
      if (stale.nonempty()) {
        stale.remove();
        structureChanged = true;
      }

      for (const definition of [...nodes, ...edges]) {
        const existing = cy.getElementById(definition.data.id!);
        if (existing.nonempty()) {
          existing.data(definition.data);
          existing.classes(definition.classes ?? "");
          // A map whose world position arrived later moves to it.
          const target = definition.position;
          if (target && existing.isNode()) {
            const current = existing.position();
            if (current.x !== target.x || current.y !== target.y) {
              existing.unlock().position(target);
              structureChanged = true;
            }
            existing.lock();
          }
          continue;
        }

        if (definition.group === "nodes") {
          definition.position ??= initialPosition(cy, definition.data.id!, connections, unknownPortals);
        }
        cy.add(definition);
        structureChanged = true;
      }
    });

    if (structureChanged && cy.nodes().nonempty()) runLayout(cy, wasEmpty);
  }, [zones, connections, unknownPortals, now, homeZoneId]);

  useEffect(() => {
    const cy = cyRef.current;
    if (!cy) return;

    cy.batch(() => {
      cy.elements().removeClass("faded").unselect();
      const element = selection ? cy.getElementById(selection.id) : null;
      if (!element || element.empty()) return;

      element.select();
      const keep =
        selection?.kind === "zone" ? element.closedNeighborhood() : element.union(element.connectedNodes());
      cy.elements().not(keep).addClass("faded");
    });
  }, [selection, connections, unknownPortals]);

  useEffect(() => {
    const cy = cyRef.current;
    const node = focus ? cy?.getElementById(focus.zoneId) : null;
    if (!cy || !node || node.empty()) return;
    cy.animate({ center: { eles: node }, zoom: Math.max(cy.zoom(), 1.1) }, { duration: 400 });
  }, [focus]);

  // After the elements effect above, which resets the classes on every refresh.
  useEffect(() => {
    const cy = cyRef.current;
    if (!cy) return;

    cy.batch(() => {
      cy.elements().removeClass("route route-end");
      if (!route) return;
      for (const id of [...route.zoneIds, ...route.connectionIds]) cy.getElementById(id).addClass("route");
      cy.getElementById(route.zoneIds[0]).addClass("route-end");
      cy.getElementById(route.zoneIds[route.zoneIds.length - 1]).addClass("route-end");
    });
  }, [route, zones, connections, unknownPortals, now, homeZoneId]);

  // A new route is brought into view once, not on every refresh.
  const routeKey = route ? route.zoneIds.join(">") : "";
  useEffect(() => {
    const cy = cyRef.current;
    if (!cy || !routeKey) return;
    let nodes = cy.collection();
    for (const id of routeKey.split(">")) nodes = nodes.union(cy.getElementById(id));
    if (nodes.empty()) return;
    if (nodes.length === 1) cy.animate({ center: { eles: nodes }, zoom: Math.max(cy.zoom(), 1.1) }, { duration: 400 });
    else cy.animate({ fit: { eles: nodes, padding: 90 } }, { duration: 400 });
  }, [routeKey]);

  const fit = () => cyRef.current?.animate({ fit: { eles: cyRef.current.elements(), padding: 60 } }, { duration: 300 });

  // Cytoscape forces `position: relative` on its container with an un-layered rule
  // that beats Tailwind utilities, so the absolute positioning lives on a wrapper.
  return (
    <>
      <div className="absolute inset-0">
        <div ref={containerRef} className="h-full w-full" />
      </div>
      <div className="absolute right-3 top-3 flex gap-2">
        <button
          type="button"
          onClick={fit}
          className="rounded-md border border-line bg-ink-900/90 px-2.5 py-1 text-xs text-mute hover:text-text"
        >
          Fit
        </button>
      </div>
    </>
  );
}
