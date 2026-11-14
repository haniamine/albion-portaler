"use client";

import { EXPIRING_SOON_MS, formatAgo, formatTimeLeft, timeLeftMs } from "@/lib/format";
import type { ConnectionDto } from "@/lib/types";
import { tierLabel, type Zone } from "@/lib/zone-colors";
import { SizeBadge, ZoneDot } from "./controls";

function ZoneLabel({ zoneId, zones }: { zoneId: string; zones: Map<string, Zone> }) {
  const zone = zones.get(zoneId);
  return (
    <span className="flex min-w-0 items-center gap-1.5">
      <ZoneDot zone={zone} />
      <span className="truncate">{zone?.name ?? zoneId}</span>
      {tierLabel(zone) ? <span className="shrink-0 text-xs text-mute">{tierLabel(zone)}</span> : null}
    </span>
  );
}

// One portal as seen from `fromZoneId`, or both ends stacked when it is null.
export default function PortalRow({
  connection,
  fromZoneId,
  zones,
  now,
  onClick
}: {
  connection: ConnectionDto;
  fromZoneId: string | null;
  zones: Map<string, Zone>;
  now: number;
  onClick: () => void;
}) {
  const ends = fromZoneId
    ? [connection.zoneA === fromZoneId ? connection.zoneB : connection.zoneA]
    : [connection.zoneA, connection.zoneB];
  const closingSoon = timeLeftMs(connection, now) < EXPIRING_SOON_MS;

  return (
    <button
      type="button"
      onClick={onClick}
      className="flex w-full items-center gap-2.5 rounded-md px-2 py-1.5 text-left text-sm hover:bg-ink-800"
    >
      <span className="flex min-w-0 flex-1 flex-col gap-0.5">
        {ends.map((zoneId) => (
          <ZoneLabel key={zoneId} zoneId={zoneId} zones={zones} />
        ))}
      </span>
      {connection.kind === "exit" ? (
        <span className="text-right text-xs text-mute">
          {connection.timesSeen > 0 ? `walked ${formatAgo(connection.lastSeenAt, now)}` : "static exit"}
        </span>
      ) : (
        <>
          <SizeBadge size={connection.size} slotsLeft={connection.slotsLeft} />
          <span className={`w-16 text-right text-xs tabular-nums ${closingSoon ? "text-red-300" : "text-mute"}`}>
            {formatTimeLeft(connection, now)}
          </span>
        </>
      )}
    </button>
  );
}
