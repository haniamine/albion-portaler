import Link from "next/link";
import type { SessionUser } from "@/lib/auth";
import { formatAgo } from "@/lib/format";
import { profileStats, recentScans, type ScanKind } from "@/lib/scans";
import { getZone } from "@/lib/zones";
import Avatar from "./Avatar";
import { Card, Stat } from "./StatsPage";

const KIND_LABELS: Record<ScanKind, string> = {
  walk: "Walked through",
  tooltip: "Tooltip read",
  minimap: "Minimap count"
};

const zoneName = (id: string) => getZone(id)?.name ?? id;

// A player's page: who they are and what they scanned with the desktop client.
// isOwn adds the private parts (email, how to link the client).
export default async function ProfileView({ user, isOwn }: { user: SessionUser; isOwn: boolean }) {
  const [stats, scans] = await Promise.all([profileStats(user.id), recentScans(user.id)]);
  const now = Date.now();

  return (
    <main className="mx-auto max-w-6xl px-4 py-10">
      <section className="mb-6 flex flex-wrap items-center gap-5">
        <Avatar username={user.username} avatarUrl={user.avatarUrl} size={72} />
        <div className="min-w-0">
          <h1 className="truncate text-3xl font-bold tracking-wide">{user.username}</h1>
          <p className="mt-1 text-sm text-mute">
            Member since {user.createdAt.toISOString().slice(0, 10)}
            {isOwn ? <> · {user.email}</> : null}
          </p>
          {stats.characters.length > 0 ? (
            <div className="mt-2 flex flex-wrap gap-1.5">
              {stats.characters.map((character) => (
                <span key={character} className="rounded-full border border-line px-2 py-0.5 text-xs text-text">
                  {character}
                </span>
              ))}
            </div>
          ) : null}
        </div>
      </section>

      <div className="grid gap-4 lg:grid-cols-3">
        <Card title="Scans" className="lg:col-span-2">
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
            <Stat label="Total scans" value={stats.total.toLocaleString("en")} />
            <Stat label="Portals walked" value={stats.byKind.walk.toLocaleString("en")} />
            <Stat label="Tooltips read" value={stats.byKind.tooltip.toLocaleString("en")} />
            <Stat label="Maps scanned" value={stats.maps.toLocaleString("en")} />
          </div>
          <p className="mt-4 text-sm text-mute">
            {stats.lastScanAt ? `Last scan ${formatAgo(stats.lastScanAt.toISOString(), now)}.` : "No scan yet."}
          </p>
        </Card>

        <Card title="Level and XP" badge="Coming soon">
          <div className="mb-3 flex items-baseline justify-between">
            <p className="text-3xl font-bold text-text">Level —</p>
            <p className="text-sm text-mute">— XP</p>
          </div>
          <div className="h-2 rounded-full bg-ink-700" />
          <p className="mt-3 text-sm text-mute">Every portal mapped will earn XP and a place on the leaderboard.</p>
        </Card>

        {isOwn && stats.total === 0 ? (
          <Card title="Link the desktop client" className="lg:col-span-3">
            <p className="text-sm text-mute">
              Open <span className="text-text">Settings</span> in the Albion Portaler client and sign in with this
              username and password. Your scans then show up here.
            </p>
          </Card>
        ) : null}

        <Card title="Recent scans" className="lg:col-span-3">
          {scans.length === 0 ? (
            <p className="text-sm text-mute">Nothing scanned yet.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[36rem] text-left text-sm">
                <thead className="text-mute">
                  <tr className="border-b border-line">
                    <th className="py-2 pr-4 font-medium">When</th>
                    <th className="py-2 pr-4 font-medium">Scan</th>
                    <th className="py-2 pr-4 font-medium">Map</th>
                    <th className="py-2 font-medium">Character</th>
                  </tr>
                </thead>
                <tbody>
                  {scans.map((scan) => (
                    <tr key={scan.id} className="border-b border-line/50 last:border-0">
                      <td className="py-2.5 pr-4 text-mute">{formatAgo(scan.observedAt.toISOString(), now)}</td>
                      <td className="py-2.5 pr-4">{KIND_LABELS[scan.kind as ScanKind] ?? scan.kind}</td>
                      <td className="py-2.5 pr-4">
                        <Link href={`/?zone=${encodeURIComponent(scan.mapId)}`} className="hover:text-brand">
                          {zoneName(scan.mapId)}
                        </Link>
                        {scan.toMapId ? (
                          <>
                            {" → "}
                            <Link href={`/?zone=${encodeURIComponent(scan.toMapId)}`} className="hover:text-brand">
                              {zoneName(scan.toMapId)}
                            </Link>
                          </>
                        ) : null}
                        {scan.portalCount !== null ? (
                          <span className="text-mute"> · {scan.portalCount} portal(s)</span>
                        ) : null}
                      </td>
                      <td className="py-2.5 text-mute">{scan.character ?? "—"}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>
    </main>
  );
}
