"use client";

import { useState, type ReactNode } from "react";
import { formatDuration } from "@/lib/format";
import { MAP_KIND_LABELS, MAP_KINDS, SAFE_KINDS, type MapKind, type Route, type RouteStep } from "@/lib/route";
import { hasRouteQuery, qualityFamily, type RouteForm } from "@/lib/route-form";
import { BLACK_ZONE_QUALITIES, PORTAL_SIZES, ROAD_QUALITIES, tierLabel, type Zone } from "@/lib/zone-colors";
import { PanelTitle, SizeBadge, ZoneDot, ZoneInput } from "./controls";

const TIERS = [3, 4, 5, 6, 7, 8];
const HOPS = [1, 2, 3, 4, 5, 6, 8, 10, 15];
const INPUT = "rounded-md border border-line bg-ink-950 px-2 py-1.5 text-sm outline-none focus:border-brand";

function Chip({ active, onClick, children }: { active: boolean; onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`rounded-md border px-2 py-1 text-xs font-medium transition-colors ${
        active ? "border-brand bg-brand/15 text-brand" : "border-line text-mute hover:text-text"
      }`}
    >
      {children}
    </button>
  );
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="mt-3">
      <p className="mb-1.5 text-xs text-mute">{label}</p>
      {children}
    </div>
  );
}

const sameKinds = (first: MapKind[], second: MapKind[]) =>
  first.length === second.length && first.every((kind) => second.includes(kind));

// "2h 05m", "≤ 21h" while the closing time is the 24h estimate.
function timeLeft(expiresAt: string, known: boolean, now: number): string {
  const ms = Date.parse(expiresAt) - now;
  return known || ms <= 0 ? formatDuration(ms) : `≤ ${Math.ceil(ms / 3_600_000)}h`;
}

function validity(route: Route, now: number): string {
  if (route.expiresAt === null) return "always open";
  return `open ${timeLeft(route.expiresAt, route.expiresKnown, now)}`;
}

const jumps = (count: number) => `${count} jump${count === 1 ? "" : "s"}`;

function StepVia({ via, now }: { via: NonNullable<RouteStep["via"]>; now: number }) {
  return (
    <div className="ml-[5px] flex items-center gap-2 border-l border-dashed border-line py-1 pl-4 text-xs text-mute">
      {via.kind === "exit" ? (
        "static exit"
      ) : (
        <>
          portal <SizeBadge size={via.size} />
          {via.expiresAt ? <span>{timeLeft(via.expiresAt, via.expiresKnown, now)}</span> : null}
        </>
      )}
    </div>
  );
}

export default function RoutePanel({
  zones,
  routableZones,
  now,
  fromId,
  selectedZoneId,
  form,
  routes,
  selectedTargetId,
  onFromChange,
  onFormChange,
  onSelectRoute,
  onSelectZone,
  shareUrl,
  onClose
}: {
  zones: Map<string, Zone>;
  // Maps with at least one exit or portal.
  routableZones: Zone[];
  now: number;
  fromId: string | null;
  selectedZoneId: string | null;
  form: RouteForm;
  routes: Route[];
  selectedTargetId: string | null;
  onFromChange: (zoneId: string) => void;
  onFormChange: (form: RouteForm) => void;
  onSelectRoute: (targetId: string) => void;
  onSelectZone: (zoneId: string) => void;
  shareUrl: string | null;
  onClose: () => void;
}) {
  const [copied, setCopied] = useState(false);
  const set = (changes: Partial<RouteForm>) => onFormChange({ ...form, ...changes });
  const from = fromId ? zones.get(fromId) : undefined;
  const family = qualityFamily(form.kinds);
  const selected = routes.find((route) => route.targetId === selectedTargetId) ?? routes[0];

  const toggleKind = (kind: MapKind) => {
    const kinds = form.kinds.includes(kind) ? form.kinds.filter((item) => item !== kind) : [...form.kinds, kind];
    // A quality picked for black zones means nothing for roads, and the other way round.
    set({ kinds, quality: qualityFamily(kinds) === family ? form.quality : null });
  };

  const copyLink = async () => {
    if (!shareUrl) return;
    try {
      await navigator.clipboard.writeText(shareUrl);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1500);
    } catch {
      // Clipboard blocked: the link is still in the address bar of a shared page.
    }
  };

  return (
    <section className="border-b border-line p-4">
      <div className="flex items-start justify-between">
        <PanelTitle>Route</PanelTitle>
        <button type="button" onClick={onClose} className="-mt-0.5 text-xs text-mute hover:text-text">
          Close
        </button>
      </div>

      <p className="mb-1.5 text-xs text-mute">From</p>
      {fromId ? (
        <button
          type="button"
          onClick={() => onSelectZone(fromId)}
          className="mb-2 flex w-full items-center gap-2 rounded-md border border-line px-2.5 py-1.5 text-left text-sm hover:border-brand"
        >
          <ZoneDot zone={from} />
          <span className="min-w-0 flex-1 truncate font-medium">{from?.name ?? fromId}</span>
          <span className="text-xs text-mute">{tierLabel(from)}</span>
        </button>
      ) : null}
      <div className="flex gap-2">
        <div className="min-w-0 flex-1">
          <ZoneInput
            zones={routableZones}
            value={null}
            onChange={(zoneId) => zoneId && onFromChange(zoneId)}
            placeholder={fromId ? "Start from another map…" : "Type the map you start from…"}
          />
        </div>
        {selectedZoneId && selectedZoneId !== fromId ? (
          <button
            type="button"
            onClick={() => onFromChange(selectedZoneId)}
            className="shrink-0 rounded-md border border-line px-2.5 text-xs text-mute hover:border-brand hover:text-brand"
          >
            Use selected map
          </button>
        ) : null}
      </div>

      <Field label="Looking for">
        <div className="flex flex-wrap gap-1.5">
          <Chip
            active={sameKinds(form.kinds, SAFE_KINDS)}
            onClick={() => set({ kinds: sameKinds(form.kinds, SAFE_KINDS) ? [] : [...SAFE_KINDS], quality: null })}
          >
            Safe zone
          </Chip>
          <span className="mx-0.5 w-px self-stretch bg-line" />
          {MAP_KINDS.map((kind) => (
            <Chip key={kind} active={form.kinds.includes(kind)} onClick={() => toggleKind(kind)}>
              {MAP_KIND_LABELS[kind]}
            </Chip>
          ))}
        </div>
      </Field>

      <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
        <label className="flex items-center gap-2">
          <span className="text-xs text-mute">Tier</span>
          <select
            value={form.tier ?? ""}
            onChange={(event) => set({ tier: event.target.value ? Number(event.target.value) : null })}
            className={INPUT}
          >
            <option value="">Any</option>
            {TIERS.map((tier) => (
              <option key={tier} value={tier}>
                T{tier}
              </option>
            ))}
          </select>
        </label>
        {form.tier !== null && form.tier < 8 ? (
          <label className="flex items-center gap-1.5 text-xs text-mute">
            <input type="checkbox" checked={form.tierOrHigher} onChange={(event) => set({ tierOrHigher: event.target.checked })} />
            or higher
          </label>
        ) : null}

        {family ? (
          <label className="flex items-center gap-2">
            <span className="text-xs text-mute">Quality</span>
            <select value={form.quality ?? ""} onChange={(event) => set({ quality: event.target.value || null })} className={INPUT}>
              <option value="">Any</option>
              {(family === "black" ? BLACK_ZONE_QUALITIES : ROAD_QUALITIES).map((quality) => (
                <option key={quality} value={quality}>
                  {family === "black" ? `Q${quality}` : quality}
                </option>
              ))}
            </select>
          </label>
        ) : null}
        {family === "black" && form.quality !== null && form.quality !== "6" ? (
          <label className="flex items-center gap-1.5 text-xs text-mute">
            <input
              type="checkbox"
              checked={form.qualityOrHigher}
              onChange={(event) => set({ qualityOrHigher: event.target.checked })}
            />
            or higher
          </label>
        ) : null}
      </div>

      <Field label="Name contains (optional)">
        <input
          value={form.name}
          onChange={(event) => set({ name: event.target.value })}
          placeholder="e.g. qii at"
          className={`${INPUT} w-full px-3 placeholder:text-mute/70`}
        />
      </Field>

      <Field label="Show">
        <div className="flex flex-wrap items-center gap-1.5">
          <Chip active={!form.reach} onClick={() => set({ reach: false })}>
            The nearest
          </Chip>
          <Chip active={form.reach} onClick={() => set({ reach: true })}>
            All within
          </Chip>
          <select
            value={form.maxHops}
            onChange={(event) => set({ maxHops: Number(event.target.value), reach: true })}
            className={`${INPUT} py-1 text-xs`}
          >
            {HOPS.map((hops) => (
              <option key={hops} value={hops}>
                {jumps(hops)}
              </option>
            ))}
          </select>
        </div>
      </Field>

      <div className="mt-3 flex flex-wrap gap-x-5 gap-y-3">
        <div>
          <p className="mb-1.5 text-xs text-mute">Prefer</p>
          <div className="flex gap-1.5">
            <Chip active={form.prefer === "shortest"} onClick={() => set({ prefer: "shortest" })}>
              Shortest
            </Chip>
            <Chip active={form.prefer === "safest"} onClick={() => set({ prefer: "safest" })}>
              Safest
            </Chip>
          </div>
        </div>
        <div>
          <p className="mb-1.5 text-xs text-mute">Party (portal size needed)</p>
          <div className="flex gap-1.5">
            {PORTAL_SIZES.map((size) => (
              <Chip key={size} active={form.partySize === size} onClick={() => set({ partySize: size })}>
                {size === 2 ? "1–2" : `up to ${size}`}
              </Chip>
            ))}
          </div>
        </div>
      </div>

      <div className="mt-4 border-t border-line pt-3">
        {!fromId ? (
          <p className="text-sm text-mute">Pick where you start: type a map above, or click one on the map.</p>
        ) : !hasRouteQuery(form) ? (
          <p className="text-sm text-mute">Pick what you are looking for.</p>
        ) : routes.length === 0 ? (
          <p className="text-sm text-mute">
            {form.name.trim() && form.name.replace(/\s/g, "").length < 3
              ? "Type at least 3 letters of the name."
              : `Nothing found from here${form.reach ? ` within ${jumps(form.maxHops)}` : ""} with the known exits and open portals.`}
          </p>
        ) : (
          <>
            <p className="mb-1.5 text-xs text-mute">
              {form.reach
                ? `${routes.length} map${routes.length === 1 ? "" : "s"} within ${jumps(form.maxHops)}`
                : "Nearest first"}
            </p>
            <div className="-mx-2 max-h-64 overflow-y-auto">
              {routes.map((route) => {
                const target = zones.get(route.targetId);
                const active = route === selected;
                return (
                  <button
                    key={route.targetId}
                    type="button"
                    onClick={() => onSelectRoute(route.targetId)}
                    className={`flex w-full items-center gap-2.5 rounded-md px-2 py-1.5 text-left text-sm ${
                      active ? "bg-ink-800" : "hover:bg-ink-800"
                    }`}
                  >
                    <ZoneDot zone={target} />
                    <span className={`min-w-0 flex-1 truncate ${active ? "font-semibold" : ""}`}>{target?.name ?? route.targetId}</span>
                    <span className="text-xs text-mute">{tierLabel(target)}</span>
                    <span className="w-16 text-right text-xs text-text">{route.hops === 0 ? "here" : jumps(route.hops)}</span>
                  </button>
                );
              })}
            </div>

            {selected ? (
              <div className="mt-3 rounded-md border border-line p-3">
                <p className="text-sm">
                  {selected.hops === 0 ? (
                    "You are already there."
                  ) : (
                    <>
                      <span className="font-semibold">{jumps(selected.hops)}</span>
                      <span className="text-mute"> · {validity(selected, now)}</span>
                      {selected.dangerous > 0 ? (
                        <span className="text-mute">
                          {" "}
                          · {selected.dangerous} red, black or road
                        </span>
                      ) : null}
                    </>
                  )}
                </p>
                {selected.unknownSize && form.partySize !== 2 ? (
                  <p className="mt-1 text-xs text-amber-300">A portal on the way has no size set: it may be too small.</p>
                ) : null}
                {selected.expiresAt !== null && !selected.expiresKnown ? (
                  <p className="mt-1 text-xs text-mute">Times shown with ≤ are estimates: a portal may close sooner.</p>
                ) : null}

                <div className="mt-2">
                  {selected.steps.map((step) => {
                    const zone = zones.get(step.zoneId);
                    return (
                      <div key={step.zoneId}>
                        {step.via ? <StepVia via={step.via} now={now} /> : null}
                        <button
                          type="button"
                          onClick={() => onSelectZone(step.zoneId)}
                          className="flex w-full items-center gap-2.5 rounded py-0.5 text-left text-sm hover:text-brand"
                        >
                          <ZoneDot zone={zone} />
                          <span className="min-w-0 flex-1 truncate">{zone?.name ?? step.zoneId}</span>
                          <span className="text-xs text-mute">{tierLabel(zone)}</span>
                        </button>
                      </div>
                    );
                  })}
                </div>
              </div>
            ) : null}

            {shareUrl ? (
              <button type="button" onClick={copyLink} className="mt-3 text-xs text-mute hover:text-brand">
                {copied ? "Link copied" : "Copy a link to this route"}
              </button>
            ) : null}
          </>
        )}
      </div>
    </section>
  );
}
