import { CHEST_LABELS, type ChestRarity, type ResourceType, type Zone } from "@/lib/zone-colors";

const GATHERING_LABELS: Record<ResourceType, string> = {
  FIBER: "fiber",
  HIDE: "hide",
  ORE: "ore",
  ROCK: "stone",
  WOOD: "wood"
};

// Display order and icons, as in MapContentsStrip.cs in the client.
const ITEMS: { icon: string; label: string; count: (zone: Zone) => number }[] = [
  {
    icon: "dungeon",
    label: "dungeon",
    count: (zone) => Object.values(zone.dens ?? {}).reduce((sum, count) => sum + (count ?? 0), 0)
  },
  ...(["largeGold", "smallGold", "rare", "common"] as ChestRarity[]).map((rarity) => ({
    icon: `chest-${rarity.replace(/[A-Z]/g, (letter) => `-${letter.toLowerCase()}`)}`,
    label: `${CHEST_LABELS[rarity]} chest`,
    count: (zone: Zone) => zone.chests?.[rarity] ?? 0
  })),
  ...(Object.keys(GATHERING_LABELS) as ResourceType[]).map((type) => ({
    icon: GATHERING_LABELS[type],
    label: `${GATHERING_LABELS[type]} spot`,
    count: (zone: Zone) => zone.gathering?.[type] ?? 0
  }))
];

// A map's dungeons, chests and large gathering spots as Albion Online icons, with a
// count badge when there is more than one.
export default function MapContentsIcons({ zone }: { zone: Zone }) {
  const entries = ITEMS.map((item) => ({ ...item, total: item.count(zone) })).filter((entry) => entry.total > 0);
  if (entries.length === 0) return null;

  return (
    <div className="flex flex-wrap gap-2">
      {entries.map(({ icon, label, total }) => {
        const title = `${total} ${label}${total > 1 ? "s" : ""}`;
        return (
          <span
            key={icon}
            title={title}
            className="relative flex h-9 w-10 items-center justify-center rounded-lg border border-line bg-ink-800"
          >
            <img src={`/map-icons/${icon}.png`} alt={title} className="h-7 w-8 object-contain" />
            {total > 1 ? (
              <span className="absolute -right-1.5 -top-1.5 flex h-4 min-w-4 items-center justify-center rounded-full bg-blue-600 px-1 text-[10px] font-bold text-white">
                {total}
              </span>
            ) : null}
          </span>
        );
      })}
    </div>
  );
}
