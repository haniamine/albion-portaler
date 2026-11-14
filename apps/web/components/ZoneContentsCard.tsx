"use client";

import { useEffect, useState } from "react";
import type { MapChanges } from "@/lib/api-client";
import {
  CHEST_LABELS,
  CHEST_RARITIES,
  DEN_KINDS,
  RESOURCE_TYPES,
  BLACK_ZONE_QUALITIES,
  CONTENT_FIELDS,
  ROAD_QUALITIES,
  type ChestRarity,
  type ContentField,
  type ResourceType,
  type Zone,
  type ZoneContents,
  type ZoneQuality,
  type ZoneResource
} from "@/lib/zone-colors";

const RESOURCE_LABELS: Record<ResourceType, string> = {
  FIBER: "Fiber",
  HIDE: "Hide",
  ORE: "Ore",
  ROCK: "Stone",
  WOOD: "Wood"
};

const CHEST_COLORS: Record<ChestRarity, string> = {
  common: "#22c55e",
  rare: "#38bdf8",
  smallGold: "#facc15",
  largeGold: "#facc15"
};

const FIELDS = CONTENT_FIELDS;
type Field = ContentField;

// "Ore T4 ×3, T5 ×2 · Wood T6 ×3"
function formatResources(resources: ZoneResource[]): string {
  return RESOURCE_TYPES.flatMap((type) => {
    const entries = resources.filter((resource) => resource.type === type).sort((a, b) => a.tier - b.tier);
    return entries.length === 0
      ? []
      : [`${RESOURCE_LABELS[type]} ${entries.map((entry) => `T${entry.tier} ×${entry.count}`).join(", ")}`];
  }).join(" · ");
}

function formatCounts(
  counts: Partial<Record<string, number>> | undefined,
  labels: Partial<Record<string, string>> = {}
): string | null {
  const parts = Object.entries(counts ?? {}).filter(([, count]) => count);
  return parts.length === 0 ? null : parts.map(([key, count]) => `${count} ${labels[key] ?? key}`).join(" · ");
}

// Zero counts dropped and missing lists empty, so an untouched form saves nothing.
function normalize(field: Field, value: ZoneContents[Field]): unknown {
  if (field === "resources") return value ?? [];
  if (field === "dens" || field === "chests" || field === "gathering") {
    return Object.fromEntries(Object.entries((value as Record<string, number> | undefined) ?? {}).filter(([, count]) => count > 0));
  }
  return value ?? null;
}

const inputClass =
  "w-full rounded-md border border-line bg-ink-950 px-2 py-1.5 text-sm outline-none focus:border-brand";

// The fixed contents of a map: game data, chests and gathering spots from
// albionmaps.com.br, possibly corrected by players. `zone` is a maps row.
export default function ZoneContentsCard({
  zone,
  onSave
}: {
  zone: Zone;
  onSave: (changes: MapChanges) => Promise<void>;
}) {
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState<ZoneContents>(zone);
  const [status, setStatus] = useState<{ error: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    setEditing(false);
    setStatus(null);
  }, [zone.id]);

  const edited = new Set<Field>(zone.edited ?? []);
  const mark = (field: Field) => (edited.has(field) ? <span className="text-purple-300"> ·  edited</span> : null);

  const startEditing = () => {
    setDraft({
      ...zone,
      resources: zone.resources ?? [],
      dens: zone.dens ?? {},
      chests: zone.chests ?? {},
      gathering: zone.gathering ?? {}
    });
    setStatus(null);
    setEditing(true);
  };

  const run = async (changes: MapChanges, done: string) => {
    setBusy(true);
    try {
      await onSave(changes);
      setEditing(false);
      setStatus({ error: false, text: done });
    } catch (error) {
      setStatus({ error: true, text: error instanceof Error ? error.message : "Could not save." });
    } finally {
      setBusy(false);
    }
  };

  const save = () => {
    const changes: MapChanges = {};
    for (const field of FIELDS) {
      const value = normalize(field, draft[field]);
      if (JSON.stringify(value) !== JSON.stringify(normalize(field, zone[field]))) {
        (changes as Record<Field, unknown>)[field] = value;
      }
    }
    if (Object.keys(changes).length === 0) {
      setEditing(false);
      return;
    }
    void run(changes, "Saved for everyone.");
  };

  const resetAll = () =>
    run(Object.fromEntries([...edited].map((field) => [field, null])) as MapChanges, "Back to game data.");

  const setResource = (index: number, change: Partial<ZoneResource>) =>
    setDraft((current) => ({
      ...current,
      resources: (current.resources ?? []).map((resource, at) => (at === index ? { ...resource, ...change } : resource))
    }));

  const resources = zone.resources?.length ? formatResources(zone.resources) : null;
  const dens = formatCounts(zone.dens);
  const chests = formatCounts(zone.chests, CHEST_LABELS);
  const gathering = formatCounts(zone.gathering, RESOURCE_LABELS);

  if (!editing) {
    return (
      <div className="mt-4 rounded-md border border-line p-3">
        <div className="mb-2 flex items-center justify-between">
          <p className="text-xs font-semibold uppercase tracking-wider text-mute">Map contents</p>
          <button type="button" onClick={startEditing} className="text-xs text-mute hover:text-text">
            Edit
          </button>
        </div>
        <dl className="grid grid-cols-[5.5rem_1fr] gap-x-3 gap-y-1 text-sm">
          <dt className="text-mute">Tier</dt>
          <dd>
            {zone.tier ? `T${zone.tier}` : "?"}
            {mark("tier")}
          </dd>
          <dt className="text-mute">Quality</dt>
          <dd className="capitalize">
            {zone.color === "black" ? `Q${zone.quality ?? "?"}` : (zone.quality ?? "?")}
            {mark("quality")}
          </dd>
          <dt className="text-mute">Resources</dt>
          <dd>
            {resources ?? <span className="text-mute">none listed</span>}
            {mark("resources")}
          </dd>
          <dt className="text-mute">Dens</dt>
          <dd>
            {dens ?? <span className="text-mute">none</span>}
            {mark("dens")}
          </dd>
          <dt className="text-mute">Chests</dt>
          <dd>
            {chests ?? <span className="text-mute">not reported yet</span>}
            {mark("chests")}
          </dd>
          <dt className="text-mute">Gathering</dt>
          <dd>
            {gathering ?? <span className="text-mute">no large spots</span>}
            {mark("gathering")}
          </dd>
        </dl>
        {zone.albionmapsSlug ? (
          <a
            href={`https://www.albionmaps.com.br/maps/${zone.albionmapsSlug}?lang=en`}
            target="_blank"
            rel="noreferrer"
            className="mt-2 inline-block text-xs text-brand hover:underline"
          >
            Map image on albionmaps.com.br ↗
          </a>
        ) : null}
        {edited.size > 0 ? (
          <p className="mt-2 text-xs text-mute">
            Edited by {zone.updatedBy ?? "web"} ·{" "}
            <button type="button" disabled={busy} onClick={resetAll} className="underline hover:text-text">
              reset to game data
            </button>
          </p>
        ) : null}
        {status ? <p className={`mt-2 text-sm ${status.error ? "text-red-300" : "text-emerald-300"}`}>{status.text}</p> : null}
      </div>
    );
  }

  return (
    <div className="mt-4 space-y-3 rounded-md border border-brand/50 p-3">
      <p className="text-xs font-semibold uppercase tracking-wider text-mute">Edit map contents</p>
      <div className="grid grid-cols-2 gap-2">
        <label className="text-xs text-mute">
          Tier
          <select
            value={draft.tier ?? ""}
            onChange={(event) => setDraft({ ...draft, tier: event.target.value ? Number(event.target.value) : undefined })}
            className={`${inputClass} mt-1`}
          >
            <option value="">?</option>
            {[1, 2, 3, 4, 5, 6, 7, 8].map((tier) => (
              <option key={tier} value={tier}>
                T{tier}
              </option>
            ))}
          </select>
        </label>
        <label className="text-xs text-mute">
          Quality
          <select
            value={draft.quality ?? ""}
            onChange={(event) => setDraft({ ...draft, quality: (event.target.value || undefined) as ZoneQuality | undefined })}
            className={`${inputClass} mt-1 capitalize`}
          >
            <option value="">?</option>
            {(zone.color === "black" ? BLACK_ZONE_QUALITIES : ROAD_QUALITIES).map((quality) => (
              <option key={quality} value={quality}>
                {zone.color === "black" ? `Q${quality}` : quality}
              </option>
            ))}
          </select>
        </label>
      </div>

      <div>
        <p className="mb-1 text-xs text-mute">Chests</p>
        <div className="grid grid-cols-4 gap-2">
          {CHEST_RARITIES.map((rarity) => (
            <label key={rarity} className="text-xs capitalize" style={{ color: CHEST_COLORS[rarity] }}>
              {CHEST_LABELS[rarity]}
              <input
                type="number"
                min={0}
                max={50}
                value={draft.chests?.[rarity] ?? 0}
                onChange={(event) =>
                  setDraft({ ...draft, chests: { ...draft.chests, [rarity]: Math.max(0, Number(event.target.value) || 0) } })
                }
                className={`${inputClass} mt-1 text-text`}
              />
            </label>
          ))}
        </div>
      </div>

      <div>
        <p className="mb-1 text-xs text-mute">Dens (dungeon entrances)</p>
        <div className="grid grid-cols-3 gap-2">
          {DEN_KINDS.map((kind) => (
            <label key={kind} className="text-xs capitalize text-mute">
              {kind}
              <input
                type="number"
                min={0}
                max={20}
                value={draft.dens?.[kind] ?? 0}
                onChange={(event) =>
                  setDraft({ ...draft, dens: { ...draft.dens, [kind]: Math.max(0, Number(event.target.value) || 0) } })
                }
                className={`${inputClass} mt-1 text-text`}
              />
            </label>
          ))}
        </div>
      </div>

      <div>
        <p className="mb-1 text-xs text-mute">Large gathering spots</p>
        <div className="grid grid-cols-5 gap-2">
          {RESOURCE_TYPES.map((type) => (
            <label key={type} className="text-xs text-mute">
              {RESOURCE_LABELS[type]}
              <input
                type="number"
                min={0}
                max={20}
                value={draft.gathering?.[type] ?? 0}
                onChange={(event) =>
                  setDraft({ ...draft, gathering: { ...draft.gathering, [type]: Math.max(0, Number(event.target.value) || 0) } })
                }
                className={`${inputClass} mt-1 text-text`}
              />
            </label>
          ))}
        </div>
      </div>

      <div>
        <p className="mb-1 text-xs text-mute">Gathering resources</p>
        <div className="space-y-1.5">
          {(draft.resources ?? []).map((resource, index) => (
            <div key={index} className="flex gap-1.5">
              <select
                value={resource.type}
                onChange={(event) => setResource(index, { type: event.target.value as ResourceType })}
                className={inputClass}
              >
                {RESOURCE_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {RESOURCE_LABELS[type]}
                  </option>
                ))}
              </select>
              <select
                value={resource.tier}
                onChange={(event) => setResource(index, { tier: Number(event.target.value) })}
                className={`${inputClass} w-20`}
              >
                {[1, 2, 3, 4, 5, 6, 7, 8].map((tier) => (
                  <option key={tier} value={tier}>
                    T{tier}
                  </option>
                ))}
              </select>
              <input
                type="number"
                min={1}
                max={99}
                value={resource.count}
                onChange={(event) => setResource(index, { count: Math.max(1, Number(event.target.value) || 1) })}
                className={`${inputClass} w-16`}
              />
              <button
                type="button"
                aria-label="Remove resource"
                onClick={() =>
                  setDraft({ ...draft, resources: (draft.resources ?? []).filter((_, at) => at !== index) })
                }
                className="px-1.5 text-mute hover:text-red-300"
              >
                ×
              </button>
            </div>
          ))}
          <button
            type="button"
            onClick={() =>
              setDraft({
                ...draft,
                resources: [...(draft.resources ?? []), { type: "ORE", tier: draft.tier ?? 4, count: 1 }]
              })
            }
            className="text-xs text-brand hover:underline"
          >
            + Add resource
          </button>
        </div>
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
        <button
          type="button"
          disabled={busy}
          onClick={() => setEditing(false)}
          className="rounded-md border border-line px-3 py-2 text-sm text-mute hover:text-text"
        >
          Cancel
        </button>
      </div>
      {status ? <p className={`text-sm ${status.error ? "text-red-300" : "text-emerald-300"}`}>{status.text}</p> : null}
    </div>
  );
}
