"use client";

import { useEffect, useId, useState, type ReactNode } from "react";
import { PORTAL_SIZES, SIZE_COLORS, tierLabel, zoneStyle, type PortalSize, type Zone } from "@/lib/zone-colors";

export function ZoneDot({ zone, size = 10 }: { zone: Zone | undefined; size?: number }) {
  const style = zoneStyle(zone);
  return (
    <span
      className="inline-block shrink-0 rounded-full"
      style={{ width: size, height: size, background: style.fill, boxShadow: `0 0 0 1.5px ${style.border}` }}
    />
  );
}

// Shows "6/7" once free slots were read from the in-game tooltip, else the size.
export function SizeBadge({ size, slotsLeft = null }: { size: PortalSize | null; slotsLeft?: number | null }) {
  const color = size ? SIZE_COLORS[size] : SIZE_COLORS.unknown;
  return (
    <span
      className="inline-flex min-w-7 justify-center rounded px-1.5 py-0.5 text-xs font-semibold"
      style={{ color, background: `${color}22`, boxShadow: `inset 0 0 0 1px ${color}55` }}
    >
      {slotsLeft !== null ? `${slotsLeft}/${size ?? "?"}` : (size ?? "?")}
    </span>
  );
}

export function SizePicker({
  value,
  onChange,
  allowUnknown = false
}: {
  value: PortalSize | null;
  onChange: (size: PortalSize | null) => void;
  allowUnknown?: boolean;
}) {
  const options: (PortalSize | null)[] = allowUnknown ? [...PORTAL_SIZES, null] : PORTAL_SIZES;
  return (
    <div className="flex gap-1.5">
      {options.map((size) => {
        const active = size === value;
        const color = size ? SIZE_COLORS[size] : SIZE_COLORS.unknown;
        return (
          <button
            key={size ?? "unknown"}
            type="button"
            onClick={() => onChange(size)}
            className="flex-1 rounded-md border px-2 py-1.5 text-sm font-semibold transition-colors"
            style={{
              borderColor: active ? color : "var(--color-line)",
              background: active ? `${color}26` : "transparent",
              color: active ? color : "var(--color-mute)"
            }}
          >
            {size ?? "?"}
          </button>
        );
      })}
    </div>
  );
}

// Text input with autocomplete over zone names; reports the matching zone id.
export function ZoneInput({
  zones,
  value,
  onChange,
  placeholder
}: {
  zones: Zone[];
  value: string | null;
  onChange: (zoneId: string | null) => void;
  placeholder: string;
}) {
  const listId = useId();
  const [text, setText] = useState("");

  useEffect(() => {
    if (value === null) setText("");
  }, [value]);

  const resolve = (input: string) => {
    const needle = input.trim().toLowerCase();
    return zones.find((zone) => zone.name.toLowerCase() === needle || zone.id.toLowerCase() === needle) ?? null;
  };

  return (
    <>
      <input
        list={listId}
        value={text}
        placeholder={placeholder}
        onChange={(event) => {
          setText(event.target.value);
          onChange(resolve(event.target.value)?.id ?? null);
        }}
        className="w-full rounded-md border border-line bg-ink-950 px-3 py-2 text-sm outline-none placeholder:text-mute/70 focus:border-brand"
      />
      <datalist id={listId}>
        {zones.map((zone) => (
          <option key={zone.id} value={zone.name}>
            {tierLabel(zone) ? `${tierLabel(zone)} · ${zone.id}` : zone.id}
          </option>
        ))}
      </datalist>
    </>
  );
}

export function PanelTitle({ children }: { children: ReactNode }) {
  return <h2 className="mb-3 text-xs font-semibold uppercase tracking-wider text-mute">{children}</h2>;
}
