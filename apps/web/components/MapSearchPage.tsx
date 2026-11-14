"use client";

import Link from "next/link";
import { useEffect, useMemo, useRef, useState } from "react";
import { api } from "@/lib/api-client";
import { highlightParts, MIN_QUERY_LETTERS, searchMaps, searchTerms } from "@/lib/map-search";
import { hasBlackZoneQuality, ZONE_STYLES, type Zone, type ZoneColor } from "@/lib/zone-colors";
import { ZoneDot } from "./controls";
import AppShell from "./AppShell";
import MapContentsIcons from "./MapContentsIcons";

const MAX_RESULTS = 60;
const HIDDEN_TYPES_KEY = "albion-portaler.search.hiddenTypes";

// Map types in legend order (road, hideout road, black, red, yellow, blue, city, other).
const TYPE_ORDER = Object.keys(ZONE_STYLES) as ZoneColor[];

const badgeClass = "shrink-0 rounded-md border border-amber-400/60 bg-amber-400/10 px-2 py-0.5 text-sm font-bold text-amber-300";

// Dropdown at the right of the search bar: untick map types to leave them out.
function TypeFilter({
  types,
  hidden,
  onChange
}: {
  types: ZoneColor[];
  hidden: Set<ZoneColor>;
  onChange: (hidden: Set<ZoneColor>) => void;
}) {
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    const close = (event: PointerEvent | KeyboardEvent) => {
      if (event instanceof KeyboardEvent ? event.key === "Escape" : !rootRef.current?.contains(event.target as Node)) {
        setOpen(false);
      }
    };
    document.addEventListener("pointerdown", close);
    document.addEventListener("keydown", close);
    return () => {
      document.removeEventListener("pointerdown", close);
      document.removeEventListener("keydown", close);
    };
  }, [open]);

  const shown = types.filter((type) => !hidden.has(type)).length;
  const toggle = (type: ZoneColor) => {
    const next = new Set(hidden);
    if (next.has(type)) next.delete(type);
    else next.add(type);
    onChange(next);
  };

  return (
    <div ref={rootRef} className="relative shrink-0">
      <button
        type="button"
        onClick={() => setOpen((value) => !value)}
        aria-expanded={open}
        className={`flex items-center gap-1.5 rounded-lg border px-3 py-1.5 text-sm ${
          shown < types.length ? "border-brand/60 text-brand" : "border-line text-mute hover:text-text"
        }`}
      >
        {shown === types.length ? "All types" : `${shown} of ${types.length} types`}
        <svg viewBox="0 0 24 24" className="size-4" fill="none" stroke="currentColor" strokeWidth="2">
          <path d="m6 9 6 6 6-6" />
        </svg>
      </button>
      {open ? (
        <div className="absolute right-0 top-full z-20 mt-2 w-60 rounded-xl border border-line bg-ink-900 p-2 shadow-2xl">
          {types.map((type) => (
            <div key={type} className="group flex items-center rounded-md px-2 py-1.5 hover:bg-ink-800">
              <label className="flex flex-1 cursor-pointer items-center gap-2.5 text-sm">
                <input type="checkbox" checked={!hidden.has(type)} onChange={() => toggle(type)} className="accent-teal-400" />
                <span
                  className="inline-block size-2.5 rounded-full"
                  style={{ background: ZONE_STYLES[type].fill, boxShadow: `0 0 0 1.5px ${ZONE_STYLES[type].border}` }}
                />
                {ZONE_STYLES[type].label}
              </label>
              <button
                type="button"
                onClick={() => onChange(new Set(types.filter((other) => other !== type)))}
                className="text-xs text-mute opacity-0 hover:text-brand group-hover:opacity-100 focus:opacity-100"
              >
                only
              </button>
            </div>
          ))}
          <button
            type="button"
            onClick={() => onChange(new Set())}
            className="mt-1 w-full rounded-md px-2 py-1.5 text-left text-xs text-mute hover:bg-ink-800 hover:text-text"
          >
            Show all types
          </button>
        </div>
      ) : null}
    </div>
  );
}

function MapCard({ zone, terms }: { zone: Zone; terms: RegExp[] }) {
  // Black zones have a quality Q1 to Q6 ("Q?" when it is not known); passages have none.
  const quality = hasBlackZoneQuality(zone) ? `Q${zone.quality ?? "?"}` : null;
  const style = ZONE_STYLES[zone.color];
  const kind = [zone.deep ? `Deep ${style.label.toLowerCase()}` : style.label, zone.color.startsWith("road") ? zone.quality : null]
    .filter(Boolean)
    .join(" · ");

  return (
    <article className="flex flex-col rounded-xl border border-line bg-ink-900 p-4 transition-colors hover:border-brand/50">
      <div className="flex items-start gap-2.5">
        <span className="mt-2">
          <ZoneDot zone={zone} size={11} />
        </span>
        <div className="min-w-0 flex-1">
          <h2 className="wrap-break-word text-lg font-semibold leading-snug">
            {highlightParts(zone.name, terms).map((part, index) =>
              part.hit ? (
                <mark key={index} className="rounded-sm bg-brand/25 text-text">
                  {part.text}
                </mark>
              ) : (
                <span key={index}>{part.text}</span>
              )
            )}
          </h2>
          <p className="text-sm capitalize text-mute">{kind}</p>
        </div>
        {zone.tier || quality ? (
          <div className="flex shrink-0 gap-1.5">
            {zone.tier ? <span className={badgeClass}>T{zone.tier}</span> : null}
            {quality ? <span className={badgeClass}>{quality}</span> : null}
          </div>
        ) : null}
      </div>

      <div className="mt-3 flex-1">
        <MapContentsIcons zone={zone} />
      </div>

      <div className="mt-4 flex items-center gap-4 text-sm">
        <Link href={`/?zone=${encodeURIComponent(zone.id)}`} className="text-brand hover:underline">
          Show on map
        </Link>
        {zone.albionmapsSlug ? (
          <a
            href={`https://www.albionmaps.com.br/maps/${zone.albionmapsSlug}?lang=en`}
            target="_blank"
            rel="noreferrer"
            className="text-mute hover:text-text"
          >
            Map image ↗
          </a>
        ) : null}
      </div>
    </article>
  );
}

export default function MapSearchPage() {
  const [maps, setMaps] = useState<Zone[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [query, setQuery] = useState("");
  const [hiddenTypes, setHiddenTypes] = useState<Set<ZoneColor>>(new Set());
  const inputRef = useRef<HTMLInputElement>(null);
  const urlRead = useRef(false);

  useEffect(() => {
    // A search can be shared as /maps?q=… (read once: the effect below rewrites the URL).
    if (!urlRead.current) {
      urlRead.current = true;
      setQuery(new URLSearchParams(window.location.search).get("q") ?? "");
      try {
        setHiddenTypes(new Set(JSON.parse(window.localStorage.getItem(HIDDEN_TYPES_KEY) ?? "[]") as ZoneColor[]));
      } catch {
        // Storage blocked or unreadable: every type shows.
      }
    }
    api
      .maps()
      .then((data) => setMaps(data.maps))
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Could not load the maps."));
  }, []);

  useEffect(() => {
    const url = new URL(window.location.href);
    if (query.trim()) url.searchParams.set("q", query.trim());
    else url.searchParams.delete("q");
    window.history.replaceState(null, "", url);
  }, [query]);

  const types = useMemo(() => TYPE_ORDER.filter((type) => maps?.some((zone) => zone.color === type)), [maps]);
  const shownMaps = useMemo(() => maps?.filter((zone) => !hiddenTypes.has(zone.color)) ?? null, [maps, hiddenTypes]);
  const terms = useMemo(() => searchTerms(query), [query]);
  const results = useMemo(() => (shownMaps ? searchMaps(shownMaps, query) : null), [shownMaps, query]);

  const changeHiddenTypes = (hidden: Set<ZoneColor>) => {
    setHiddenTypes(hidden);
    try {
      window.localStorage.setItem(HIDDEN_TYPES_KEY, JSON.stringify([...hidden]));
    } catch {
      // The filter just won't be remembered.
    }
  };

  const clear = () => {
    setQuery("");
    inputRef.current?.focus();
  };

  return (
    <AppShell page="maps">

      <main className="mx-auto max-w-6xl px-4 py-10">
        <div className="mb-8 text-center">
          <h1 className="text-4xl font-bold tracking-wide">Map search</h1>
          <p className="mt-2 text-sm text-mute">
            Every word must be in the map name, in any order: <span className="text-text">ce av</span> finds{" "}
            <span className="text-text">Cetitos-Avixnum</span>. Words can be regular expressions.
          </p>
        </div>

        <form
          onSubmit={(event) => event.preventDefault()}
          className="rounded-2xl border border-line bg-ink-900 p-5"
        >
          <div className="flex items-center gap-2 rounded-xl border border-line bg-ink-950 px-4 focus-within:border-brand focus-within:shadow-[0_0_0_3px_rgb(45_212_191/0.15)]">
            <svg viewBox="0 0 24 24" className="size-5 shrink-0 text-mute" fill="none" stroke="currentColor" strokeWidth="2">
              <circle cx="11" cy="11" r="7" />
              <path d="m20 20-3.5-3.5" />
            </svg>
            <input
              ref={inputRef}
              autoFocus
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              onKeyDown={(event) => event.key === "Escape" && clear()}
              placeholder='e.g. "Cetitos Avixnum" or "ce av"'
              aria-label="Search maps by name"
              className="h-14 min-w-0 flex-1 bg-transparent text-lg outline-none placeholder:text-mute/60"
            />
            {query ? (
              <button type="button" onClick={clear} className="rounded-md px-2 py-1 text-sm text-mute hover:text-text">
                Clear
              </button>
            ) : null}
            {types.length > 1 ? <TypeFilter types={types} hidden={hiddenTypes} onChange={changeHiddenTypes} /> : null}
          </div>
          <p className="mt-3 text-sm text-mute">
            {error ? (
              <span className="text-red-300">{error}</span>
            ) : !shownMaps ? (
              "Loading maps…"
            ) : shownMaps.length === 0 ? (
              "Every map type is unticked: pick at least one on the right."
            ) : !results ? (
              `Type at least ${MIN_QUERY_LETTERS} letters to search ${shownMaps.length} maps.`
            ) : results.length === 0 ? (
              hiddenTypes.size > 0
                ? "No map of the ticked types has all these words in its name."
                : "No map has all these words in its name."
            ) : results.length > MAX_RESULTS ? (
              `${results.length} maps, showing the first ${MAX_RESULTS}: add a word to narrow it down.`
            ) : (
              `${results.length} map${results.length > 1 ? "s" : ""}`
            )}
          </p>
        </form>

        {results && terms && results.length > 0 ? (
          <div className="mt-8 grid grid-cols-[repeat(auto-fill,minmax(17rem,1fr))] gap-4">
            {results.slice(0, MAX_RESULTS).map((zone) => (
              <MapCard key={zone.id} zone={zone} terms={terms} />
            ))}
          </div>
        ) : null}
      </main>
    </AppShell>
  );
}
