"use client";

import { useState } from "react";
import { formatAgo } from "@/lib/format";
import type { UnknownPortalDto } from "@/lib/types";
import { tierLabel, type Zone } from "@/lib/zone-colors";
import { PanelTitle, SizeBadge, ZoneDot } from "./controls";

// A portal icon seen on a minimap whose destination is not known yet.
export default function UnknownPortalPanel({
  portal,
  zones,
  now,
  onDelete,
  onSelectZone
}: {
  portal: UnknownPortalDto;
  zones: Map<string, Zone>;
  now: number;
  onDelete: () => Promise<void>;
  onSelectZone: (zoneId: string) => void;
}) {
  const [error, setError] = useState<string | null>(null);
  const zone = zones.get(portal.zoneId);

  const remove = async () => {
    if (!window.confirm("Remove this unidentified portal from the map?")) return;
    try {
      await onDelete();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Could not remove.");
    }
  };

  return (
    <section className="border-b border-line p-4">
      <PanelTitle>Unidentified portal</PanelTitle>
      <button
        type="button"
        onClick={() => onSelectZone(portal.zoneId)}
        className="flex w-full items-center gap-2 rounded-md text-left hover:text-brand"
      >
        <ZoneDot zone={zone} />
        <span className="truncate font-semibold">{zone?.name ?? portal.zoneId}</span>
        {tierLabel(zone) ? <span className="text-xs text-mute">{tierLabel(zone)}</span> : null}
      </button>
      <p className="mt-1 flex items-center gap-2 pl-0.5 text-sm text-mute">
        <span className="font-mono">→ ????</span>
        <SizeBadge size={portal.size} />
      </p>

      <p className="mt-3 text-sm text-mute">
        Seen on the minimap. Hover the portal in game (with the client running) or walk through it to learn where it
        leads.
      </p>
      <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
        <dt className="text-mute">Seen</dt>
        <dd>{formatAgo(portal.seenAt, now)}</dd>
        <dt className="text-mute">Reported by</dt>
        <dd className="truncate">{portal.reportedBy ?? "client"}</dd>
      </dl>

      <button
        type="button"
        onClick={remove}
        className="mt-4 rounded-md border border-red-400/40 px-3 py-2 text-sm text-red-300 hover:bg-red-400/10"
      >
        Remove
      </button>
      {error ? <p className="mt-2 text-sm text-red-300">{error}</p> : null}
    </section>
  );
}
