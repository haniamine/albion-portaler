import { SIZE_COLORS, ZONE_STYLES, type ZoneColor } from "@/lib/zone-colors";

const ZONE_ENTRIES: ZoneColor[] = ["road", "road-hideout", "black", "red", "yellow", "blue", "city"];

export default function Legend() {
  return (
    <div className="pointer-events-none absolute bottom-3 right-3 flex max-w-[calc(100%-5rem)] flex-wrap items-center justify-end gap-x-4 gap-y-1.5 rounded-lg border border-line bg-ink-900/90 px-3 py-2 text-xs text-mute">
      {ZONE_ENTRIES.map((color) => (
        <span key={color} className="flex items-center gap-1.5">
          <span
            className="inline-block size-2.5 rounded-full"
            style={{ background: ZONE_STYLES[color].fill, boxShadow: `0 0 0 1.5px ${ZONE_STYLES[color].border}` }}
          />
          {ZONE_STYLES[color].label}
        </span>
      ))}
      <span className="h-3 w-px bg-line" />
      {([2, 7, 20] as const).map((size) => (
        <span key={size} className="flex items-center gap-1.5">
          <span className="inline-block h-1 w-4 rounded" style={{ background: SIZE_COLORS[size] }} />
          {size}
        </span>
      ))}
      <span className="flex items-center gap-1.5">
        <span className="inline-block w-4 border-t-2 border-dashed border-mute" />
        estimated time
      </span>
      <span className="flex items-center gap-1.5">
        <span className="inline-block h-px w-4 bg-slate-500" />
        static exit
      </span>
      <span className="flex items-center gap-1.5">
        <span className="font-mono">????</span>
        seen on minimap
      </span>
    </div>
  );
}
