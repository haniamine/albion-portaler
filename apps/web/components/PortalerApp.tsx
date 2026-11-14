"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "@/lib/api-client";
import { findRoutes, readRouteParams, routeParams } from "@/lib/route";
import { DEFAULT_ROUTE_FORM, formToQuery, hasRouteQuery, queryToForm, type RouteForm } from "@/lib/route-form";
import type { ConnectionDto, UnknownPortalDto } from "@/lib/types";
import type { PortalSize, Zone } from "@/lib/zone-colors";
import AppShell from "./AppShell";
import { ZoneInput } from "./controls";
import ExitPanel from "./ExitPanel";
import Legend from "./Legend";
import PortalEditor from "./PortalEditor";
import PortalGraph, { type GraphRoute, type Selection } from "./PortalGraph";
import RoutePanel from "./RoutePanel";
import UnknownPortalPanel from "./UnknownPortalPanel";
import ZonePanel from "./ZonePanel";

const REFRESH_MS = 15_000;
const HOME_ZONE_KEY = "albion-portaler.homeZone";

function useTick(intervalMs: number) {
  const [tick, setTick] = useState(() => Date.now());
  useEffect(() => {
    const id = window.setInterval(() => setTick(Date.now()), intervalMs);
    return () => window.clearInterval(id);
  }, [intervalMs]);
  return tick;
}

export default function PortalerApp() {
  const [zoneList, setZoneList] = useState<Zone[]>([]);
  const [connections, setConnections] = useState<ConnectionDto[]>([]);
  const [unknownPortals, setUnknownPortals] = useState<UnknownPortalDto[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [clockOffset, setClockOffset] = useState(0);
  const [selection, setSelection] = useState<Selection>(null);
  const [focus, setFocus] = useState<{ zoneId: string; nonce: number } | null>(null);
  const [homeZoneId, setHomeZoneId] = useState<string | null>(null);
  const [routeOpen, setRouteOpen] = useState(false);
  const [routeFromId, setRouteFromId] = useState<string | null>(null);
  const [routeForm, setRouteForm] = useState<RouteForm>(DEFAULT_ROUTE_FORM);
  const [routeTargetId, setRouteTargetId] = useState<string | null>(null);
  const now = useTick(30_000) + clockOffset;

  // Maps come with the players' corrections already applied.
  const zones = useMemo(() => new Map(zoneList.map((zone) => [zone.id, zone])), [zoneList]);
  const graphZones = useMemo(() => {
    const ids = new Set(connections.flatMap((connection) => [connection.zoneA, connection.zoneB]));
    for (const portal of unknownPortals) ids.add(portal.zoneId);
    return zoneList.filter((zone) => ids.has(zone.id));
  }, [connections, unknownPortals, zoneList]);

  const refresh = useCallback(async () => {
    try {
      const data = await api.connections();
      setConnections(data.connections);
      setUnknownPortals(data.unknownPortals);
      setClockOffset(Date.parse(data.serverTime) - Date.now());
      setError(null);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Could not load portals.");
    } finally {
      setLoaded(true);
    }
  }, []);

  // Maps change rarely (a player edit), so they reload only when the page gets focus.
  const loadMaps = useCallback(() => {
    api
      .maps()
      .then((data) => setZoneList(data.maps))
      .catch(() => setError("Could not load zone data."));
  }, []);

  useEffect(() => {
    loadMaps();
    window.addEventListener("focus", loadMaps);

    try {
      setHomeZoneId(window.localStorage.getItem(HOME_ZONE_KEY));
    } catch {
      // Storage can be blocked; home zone is just a convenience.
    }
    return () => window.removeEventListener("focus", loadMaps);
  }, [loadMaps]);

  useEffect(() => {
    void refresh();
    const id = window.setInterval(refresh, REFRESH_MS);
    window.addEventListener("focus", refresh);
    return () => {
      window.clearInterval(id);
      window.removeEventListener("focus", refresh);
    };
  }, [refresh]);

  // "Show on map" from the map search opens /?zone=<id> with that map selected, a shared
  // route link opens /?from=<id>&kinds=… (the parameters of /api/route), and Route in the
  // sidebar of the other pages opens /?route=1.
  useEffect(() => {
    if (zoneList.length === 0) return;
    const url = new URL(window.location.href);
    if (url.searchParams.has("route")) {
      url.searchParams.delete("route");
      window.history.replaceState(null, "", url);
      setRouteOpen(true);
    }
    const fromId = url.searchParams.get("from");
    if (fromId) {
      const query = readRouteParams(url.searchParams);
      window.history.replaceState(null, "", url.pathname);
      if (query && zoneList.some((zone) => zone.id === fromId)) {
        setRouteForm(queryToForm(query.goal, query.options));
        setRouteFromId(fromId);
        setRouteOpen(true);
      }
      return;
    }

    const zoneId = url.searchParams.get("zone");
    if (!zoneId) return;
    url.searchParams.delete("zone");
    window.history.replaceState(null, "", url);
    if (zoneList.some((zone) => zone.id === zoneId)) {
      setSelection({ kind: "zone", id: zoneId });
      setFocus({ zoneId, nonce: Date.now() });
    }
  }, [zoneList]);

  // Routes are computed here, in the browser, from the exits and portals on the map.
  const routes = useMemo(() => {
    if (!routeOpen || !routeFromId || !hasRouteQuery(routeForm)) return [];
    const { goal, options } = formToQuery(routeForm);
    return findRoutes({ zones, connections, now, fromId: routeFromId, goal, options });
  }, [routeOpen, routeFromId, routeForm, zones, connections, now]);
  const shownRoute = routes.find((route) => route.targetId === routeTargetId) ?? routes[0];
  const routeKey = shownRoute?.steps.map((step) => `${step.zoneId}|${step.via?.connectionId ?? ""}`).join(">") ?? "";
  const graphRoute = useMemo<GraphRoute | null>(() => {
    if (!routeKey) return null;
    const steps = routeKey.split(">").map((step) => step.split("|"));
    return { zoneIds: steps.map(([zoneId]) => zoneId), connectionIds: steps.map(([, id]) => id).filter(Boolean) };
  }, [routeKey]);
  const shareUrl = useMemo(() => {
    if (!routeFromId || !hasRouteQuery(routeForm) || typeof window === "undefined") return null;
    const { goal, options } = formToQuery(routeForm);
    const params = routeParams(goal, options);
    return `${window.location.origin}/?from=${encodeURIComponent(routeFromId)}${params.size ? `&${params}` : ""}`;
  }, [routeFromId, routeForm]);

  const openRouteFrom = (zoneId: string) => {
    setRouteFromId(zoneId);
    setRouteTargetId(null);
    setRouteOpen(true);
  };

  const toggleHome = (zoneId: string) => {
    const next = homeZoneId === zoneId ? null : zoneId;
    setHomeZoneId(next);
    try {
      if (next) window.localStorage.setItem(HOME_ZONE_KEY, next);
      else window.localStorage.removeItem(HOME_ZONE_KEY);
    } catch {
      // Ignore blocked storage.
    }
  };

  const selectZone = (zoneId: string) => {
    setSelection({ kind: "zone", id: zoneId });
    setFocus({ zoneId, nonce: Date.now() });
  };

  const replaceConnection = (connection: ConnectionDto) =>
    setConnections((list) => [...list.filter((item) => item.id !== connection.id), connection]);

  const selectedConnection =
    selection?.kind === "connection" ? connections.find((connection) => connection.id === selection.id) : undefined;
  const selectedUnknown =
    selection?.kind === "unknown" ? unknownPortals.find((portal) => portal.id === selection.id) : undefined;
  const portals = connections.filter((connection) => connection.kind === "portal");
  const exitCount = connections.length - portals.length;
  const roadCount = graphZones.filter((zone) => zone.color.startsWith("road")).length;

  const removeConnection = async (id: string) => {
    await api.deleteConnection(id);
    setConnections((list) => list.filter((item) => item.id !== id));
    setSelection(null);
  };

  const removeUnknown = async (id: string) => {
    await api.deleteUnknownPortal(id);
    setUnknownPortals((list) => list.filter((item) => item.id !== id));
    setSelection(null);
  };

  const toggleRoute = () => {
    // Starts from the selected map when none was picked yet.
    if (!routeOpen && !routeFromId && selection?.kind === "zone") setRouteFromId(selection.id);
    setRouteOpen(!routeOpen);
  };

  const panelOpen =
    routeOpen || Boolean(selectedUnknown) || Boolean(selectedConnection) || selection?.kind === "zone";

  return (
    <AppShell page="map" routeOpen={routeOpen} onToggleRoute={toggleRoute}>
      <div className="flex h-full flex-col">
        <header className="flex flex-wrap items-center gap-x-6 gap-y-2 border-b border-line bg-ink-900 px-4 py-2.5">
          <div className="w-full max-w-xs">
            <ZoneInput
              zones={graphZones}
              value={null}
              onChange={(zoneId) => zoneId && selectZone(zoneId)}
              placeholder="Find a zone on the map…"
            />
          </div>
          <p className="text-sm text-mute">
            <span className="text-text">{portals.length}</span> portals ·{" "}
            <span className="text-text">{exitCount}</span> exits ·{" "}
            <span className="text-text">{graphZones.length}</span> zones ·{" "}
            <span className="text-text">{roadCount}</span> roads
          </p>
          <div className="ml-auto flex items-center gap-3 text-sm">
            {error ? <span className="text-red-300">{error}</span> : null}
            {homeZoneId && graphZones.some((zone) => zone.id === homeZoneId) ? (
              <button type="button" onClick={() => selectZone(homeZoneId)} className="text-purple-300 hover:underline">
                Go home
              </button>
            ) : null}
            <button type="button" onClick={refresh} className="text-mute hover:text-text">
              Refresh
            </button>
          </div>
        </header>

        <div className="flex min-h-0 flex-1 flex-col lg:flex-row">
          <main className="relative min-h-115 flex-1 overflow-hidden">
            <PortalGraph
              zones={zones}
              connections={connections}
              unknownPortals={unknownPortals}
              now={now}
              selection={selection}
              homeZoneId={homeZoneId}
              focus={focus}
              route={graphRoute}
              onSelect={setSelection}
            />
            <Legend />
            {loaded && portals.length === 0 && unknownPortals.length === 0 ? (
              <div className="pointer-events-none absolute left-3 top-3 max-w-xs rounded-lg border border-line bg-ink-900/90 px-3 py-2 text-sm text-mute">
                <p className="text-text">No open portals yet</p>
                The open world and its static exits are always shown. Walk through a Roads portal with the client to
                add one.
              </div>
            ) : null}
          </main>

          {panelOpen ? (
            <aside className="w-full shrink-0 overflow-y-auto border-t border-line bg-ink-900 lg:w-95 lg:border-l lg:border-t-0">
              {routeOpen ? (
                <RoutePanel
                  zones={zones}
                  routableZones={graphZones}
                  now={now}
                  fromId={routeFromId}
                  selectedZoneId={selection?.kind === "zone" ? selection.id : null}
                  form={routeForm}
                  routes={routes}
                  selectedTargetId={shownRoute?.targetId ?? null}
                  onFromChange={openRouteFrom}
                  onFormChange={(form) => {
                    setRouteForm(form);
                    setRouteTargetId(null);
                  }}
                  onSelectRoute={setRouteTargetId}
                  onSelectZone={selectZone}
                  shareUrl={shareUrl}
                  onClose={() => setRouteOpen(false)}
                />
              ) : null}
              {selectedUnknown ? (
                <UnknownPortalPanel
                  portal={selectedUnknown}
                  zones={zones}
                  now={now}
                  onSelectZone={selectZone}
                  onDelete={() => removeUnknown(selectedUnknown.id)}
                />
              ) : selectedConnection?.kind === "exit" ? (
                <ExitPanel
                  connection={selectedConnection}
                  zones={zones}
                  now={now}
                  onSelectZone={selectZone}
                  onDelete={() => removeConnection(selectedConnection.id)}
                />
              ) : selectedConnection ? (
                <PortalEditor
                  connection={selectedConnection}
                  zones={zones}
                  now={now}
                  onSelectZone={selectZone}
                  onSave={async (changes: { size?: PortalSize | null; timeLeftMinutes?: number }) => {
                    const { connection } = await api.updateConnection(selectedConnection.id, changes);
                    replaceConnection(connection);
                  }}
                  onDelete={() => removeConnection(selectedConnection.id)}
                />
              ) : selection?.kind === "zone" ? (
                <ZonePanel
                  zoneId={selection.id}
                  zones={zones}
                  connections={connections}
                  unknownPortals={unknownPortals}
                  now={now}
                  isHome={homeZoneId === selection.id}
                  onToggleHome={() => toggleHome(selection.id)}
                  onRouteFrom={() => openRouteFrom(selection.id)}
                  onSelectConnection={(id) => setSelection({ kind: "connection", id })}
                  onSelectUnknown={(id) => setSelection({ kind: "unknown", id })}
                  onSaveMap={async (changes) => {
                    const { map } = await api.updateMap(selection.id, changes);
                    setZoneList((list) => list.map((zone) => (zone.id === map.id ? map : zone)));
                  }}
                />
              ) : null}
            </aside>
          ) : null}
        </div>
      </div>
    </AppShell>
  );
}
