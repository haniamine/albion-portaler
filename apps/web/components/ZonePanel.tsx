"use client";

import type { MapChanges } from "@/lib/api-client";
import { formatAgo } from "@/lib/format";
import type { ConnectionDto, UnknownPortalDto } from "@/lib/types";
import { zoneSubtitle, type Zone } from "@/lib/zone-colors";
import { PanelTitle, SizeBadge, ZoneDot } from "./controls";
import PortalRow from "./PortalRow";
import ZoneContentsCard from "./ZoneContentsCard";

export default function ZonePanel({
  zoneId,
  zones,
  connections,
  unknownPortals,
  now,
  isHome,
  onToggleHome,
  onRouteFrom,
  onSelectConnection,
  onSelectUnknown,
  onSaveMap
}: {
  zoneId: string;
  zones: Map<string, Zone>;
  connections: ConnectionDto[];
  unknownPortals: UnknownPortalDto[];
  now: number;
  isHome: boolean;
  onToggleHome: () => void;
  onRouteFrom: () => void;
  onSelectConnection: (id: string) => void;
  onSelectUnknown: (id: string) => void;
  onSaveMap: (changes: MapChanges) => Promise<void>;
}) {
  const zone = zones.get(zoneId);
  const touching = connections.filter((connection) => connection.zoneA === zoneId || connection.zoneB === zoneId);
  const portals = touching.filter((connection) => connection.kind === "portal");
  const exits = touching.filter((connection) => connection.kind === "exit");
  const unknown = unknownPortals.filter((portal) => portal.zoneId === zoneId);

  return (
    <section className="border-b border-line p-4">
      <PanelTitle>Zone</PanelTitle>
      <div className="flex items-start gap-3">
        <span className="mt-1.5">
          <ZoneDot zone={zone} size={12} />
        </span>
        <div className="min-w-0 flex-1">
          <p className="truncate text-base font-semibold">{zone?.name ?? zoneId}</p>
          <p className="text-sm text-mute">
            {zoneSubtitle(zone, zoneId)} · <span className="font-mono text-xs">{zoneId}</span>
          </p>
        </div>
        <button
          type="button"
          onClick={onRouteFrom}
          className="rounded-md border border-line px-2 py-1 text-xs text-mute hover:border-brand hover:text-brand"
        >
          Route from here
        </button>
        <button
          type="button"
          onClick={onToggleHome}
          className={`rounded-md border px-2 py-1 text-xs ${
            isHome ? "border-purple-400/60 bg-purple-400/15 text-purple-300" : "border-line text-mute hover:text-text"
          }`}
        >
          {isHome ? "Home" : "Set as home"}
        </button>
      </div>

      {zone ? <ZoneContentsCard zone={zone} onSave={onSaveMap} /> : null}

      <p className="mb-1 mt-4 text-xs text-mute">
        {portals.length === 0 ? "No open portals known here." : `${portals.length} open portal${portals.length > 1 ? "s" : ""}`}
      </p>
      <div className="-mx-2">
        {portals.map((connection) => (
          <PortalRow
            key={connection.id}
            connection={connection}
            fromZoneId={zoneId}
            zones={zones}
            now={now}
            onClick={() => onSelectConnection(connection.id)}
          />
        ))}
        {unknown.map((portal) => (
          <button
            key={portal.id}
            type="button"
            onClick={() => onSelectUnknown(portal.id)}
            className="flex w-full items-center gap-2.5 rounded-md px-2 py-1.5 text-left text-sm hover:bg-ink-800"
          >
            <span className="flex-1 font-mono text-mute">????</span>
            <SizeBadge size={portal.size} />
            <span className="w-16 text-right text-xs text-mute">seen {formatAgo(portal.seenAt, now)}</span>
          </button>
        ))}
      </div>

      {exits.length > 0 ? (
        <>
          <p className="mb-1 mt-4 text-xs text-mute">Static exits</p>
          <div className="-mx-2">
            {exits.map((connection) => (
              <PortalRow
                key={connection.id}
                connection={connection}
                fromZoneId={zoneId}
                zones={zones}
                now={now}
                onClick={() => onSelectConnection(connection.id)}
              />
            ))}
          </div>
        </>
      ) : null}
    </section>
  );
}
