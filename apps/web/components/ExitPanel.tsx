"use client";

import { useState } from "react";
import { formatAgo } from "@/lib/format";
import type { ConnectionDto } from "@/lib/types";
import { tierLabel, type Zone } from "@/lib/zone-colors";
import { PanelTitle, ZoneDot } from "./controls";

// A static exit between open-world zones (or into a city gate): always open. Exits
// listed in the game data cannot be removed; one gone from it after a patch can.
export default function ExitPanel({
  connection,
  zones,
  now,
  onDelete,
  onSelectZone
}: {
  connection: ConnectionDto;
  zones: Map<string, Zone>;
  now: number;
  onDelete: () => Promise<void>;
  onSelectZone: (zoneId: string) => void;
}) {
  const [error, setError] = useState<string | null>(null);
  const inGame =
    zones.get(connection.zoneA)?.exits?.includes(connection.zoneB) === true ||
    zones.get(connection.zoneB)?.exits?.includes(connection.zoneA) === true;

  const remove = async () => {
    if (!window.confirm("Remove this exit from the map?")) return;
    try {
      await onDelete();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Could not remove.");
    }
  };

  return (
    <section className="border-b border-line p-4">
      <PanelTitle>Static exit</PanelTitle>
      <div className="space-y-1.5">
        {[connection.zoneA, connection.zoneB].map((zoneId) => {
          const zone = zones.get(zoneId);
          return (
            <button
              key={zoneId}
              type="button"
              onClick={() => onSelectZone(zoneId)}
              className="flex w-full items-center gap-2 rounded-md text-left hover:text-brand"
            >
              <ZoneDot zone={zone} />
              <span className="truncate font-semibold">{zone?.name ?? zoneId}</span>
              {tierLabel(zone) ? <span className="text-xs text-mute">{tierLabel(zone)}</span> : null}
            </button>
          );
        })}
      </div>

      <p className="mt-3 text-sm text-mute">
        {inGame
          ? "A permanent exit of the game world between these maps: always open, no portal needed."
          : "A static exit walked between these maps. It is not in the current game data, so it may be gone."}
      </p>
      <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
        <dt className="text-mute">Last walked</dt>
        <dd>{connection.timesSeen > 0 ? `${formatAgo(connection.lastSeenAt, now)} · ${connection.timesSeen}×` : "not yet"}</dd>
        <dt className="text-mute">Source</dt>
        <dd className="truncate">{connection.source === "game" ? "game data" : (connection.reportedBy ?? connection.source)}</dd>
      </dl>

      {inGame ? null : (
        <button
          type="button"
          onClick={remove}
          className="mt-4 rounded-md border border-red-400/40 px-3 py-2 text-sm text-red-300 hover:bg-red-400/10"
        >
          Remove
        </button>
      )}
      {error ? <p className="mt-2 text-sm text-red-300">{error}</p> : null}
    </section>
  );
}
