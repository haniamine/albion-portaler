"use client";

import { useEffect, useState } from "react";
import { formatAgo, formatSlots, formatTimeLeft, parseTimeLeft } from "@/lib/format";
import type { ConnectionDto } from "@/lib/types";
import { tierLabel, type PortalSize, type Zone } from "@/lib/zone-colors";
import { PanelTitle, SizePicker, ZoneDot } from "./controls";

export default function PortalEditor({
  connection,
  zones,
  now,
  onSave,
  onDelete,
  onSelectZone
}: {
  connection: ConnectionDto;
  zones: Map<string, Zone>;
  now: number;
  onSave: (changes: { size?: PortalSize | null; timeLeftMinutes?: number }) => Promise<void>;
  onDelete: () => Promise<void>;
  onSelectZone: (zoneId: string) => void;
}) {
  const [size, setSize] = useState<PortalSize | null>(connection.size);
  const [timeText, setTimeText] = useState("");
  const [status, setStatus] = useState<{ error: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    setSize(connection.size);
    setTimeText("");
    setStatus(null);
  }, [connection.id, connection.size]);

  const save = async () => {
    const minutes = timeText.trim() ? parseTimeLeft(timeText) : undefined;
    if (minutes === null) {
      setStatus({ error: true, text: "Time left looks like 3:12, 3h12 or 45m." });
      return;
    }

    const changes = {
      ...(size !== connection.size ? { size } : {}),
      ...(minutes !== undefined ? { timeLeftMinutes: minutes } : {})
    };
    if (Object.keys(changes).length === 0) return;

    setBusy(true);
    try {
      await onSave(changes);
      setTimeText("");
      setStatus({ error: false, text: "Saved." });
    } catch (error) {
      setStatus({ error: true, text: error instanceof Error ? error.message : "Could not save." });
    } finally {
      setBusy(false);
    }
  };

  const remove = async () => {
    if (!window.confirm("Remove this portal from the map?")) return;
    setBusy(true);
    try {
      await onDelete();
    } catch (error) {
      setStatus({ error: true, text: error instanceof Error ? error.message : "Could not remove." });
      setBusy(false);
    }
  };

  return (
    <section className="border-b border-line p-4">
      <PanelTitle>Portal</PanelTitle>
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

      <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
        <dt className="text-mute">Closes in</dt>
        <dd className="tabular-nums">
          {formatTimeLeft(connection, now)}
          {connection.expiresKnown ? "" : <span className="text-mute"> (estimate)</span>}
        </dd>
        {connection.slotsLeft !== null && connection.slotsSeenAt ? (
          <>
            <dt className="text-mute">Free slots</dt>
            <dd className="tabular-nums">
              {formatSlots(connection)} <span className="text-mute">· read {formatAgo(connection.slotsSeenAt, now)}</span>
            </dd>
          </>
        ) : null}
        <dt className="text-mute">Last seen</dt>
        <dd>
          {formatAgo(connection.lastSeenAt, now)} ·{" "}
          {connection.timesSeen > 0 ? `used ${connection.timesSeen}×` : "read in game"}
        </dd>
        <dt className="text-mute">Reported by</dt>
        <dd className="truncate">{connection.reportedBy ?? connection.source}</dd>
      </dl>

      <div className="mt-4 space-y-3">
        <div>
          <p className="mb-1.5 text-xs text-mute">Size</p>
          <SizePicker value={size} onChange={setSize} allowUnknown />
        </div>
        <div>
          <p className="mb-1.5 text-xs text-mute">Time left (hover the portal in game)</p>
          <input
            value={timeText}
            onChange={(event) => setTimeText(event.target.value)}
            onKeyDown={(event) => event.key === "Enter" && save()}
            placeholder="e.g. 3:12"
            className="w-full rounded-md border border-line bg-ink-950 px-3 py-2 text-sm outline-none placeholder:text-mute/70 focus:border-brand"
          />
        </div>
        <div className="flex gap-2">
          <button
            type="button"
            disabled={busy}
            onClick={save}
            className="flex-1 rounded-md bg-brand px-3 py-2 text-sm font-medium text-ink-950 hover:brightness-110 disabled:opacity-50"
          >
            Save
          </button>
          {connection.expiresKnown ? null : (
            <button
              type="button"
              disabled={busy}
              onClick={remove}
              className="rounded-md border border-red-400/40 px-3 py-2 text-sm text-red-300 hover:bg-red-400/10 disabled:opacity-50"
            >
              Remove
            </button>
          )}
        </div>
        {connection.expiresKnown ? (
          <p className="text-xs text-mute">The closing time was read in game, so this portal stays until it closes.</p>
        ) : null}
        {status ? <p className={`text-sm ${status.error ? "text-red-300" : "text-emerald-300"}`}>{status.text}</p> : null}
      </div>
    </section>
  );
}
