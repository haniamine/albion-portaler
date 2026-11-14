import type { ReactNode } from "react";
import AppShell from "./AppShell";

// Layout only: every value below is a placeholder until the data exists.
// - Scan completion: share of the Roads maps whose portals are all identified (no "????"),
//   from the connections and unknown portals the web app already stores.
// - XP and leaderboard: points per player for the portals they map (needs the character
//   name sent by the client, ClientSettings.ShareCharacterName, kept with each report).

function Card({ title, badge, children, className = "" }: {
  title: string;
  badge?: string;
  children: ReactNode;
  className?: string;
}) {
  return (
    <section className={`rounded-lg border border-line bg-ink-900 p-5 ${className}`}>
      <div className="mb-4 flex items-center justify-between gap-3">
        <h2 className="text-xs font-semibold uppercase tracking-wider text-mute">{title}</h2>
        {badge ? (
          <span className="rounded-full border border-line px-2 py-0.5 text-xs text-mute">{badge}</span>
        ) : null}
      </div>
      {children}
    </section>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <p className="text-2xl font-semibold text-text">{value}</p>
      <p className="text-sm text-mute">{label}</p>
    </div>
  );
}

function Bar({ value }: { value: number | null }) {
  return (
    <div className="h-2 overflow-hidden rounded-full bg-ink-700">
      <div className="h-full rounded-full bg-brand" style={{ width: `${value ?? 0}%` }} />
    </div>
  );
}

export default function StatsPage() {
  return (
    <AppShell page="stats">
      <main className="mx-auto max-w-6xl px-4 py-10">
        <div className="mb-8">
          <h1 className="text-3xl font-bold tracking-wide">Statistics</h1>
          <p className="mt-2 text-sm text-mute">How much of the Roads is mapped, and who maps it.</p>
        </div>

        <div className="grid gap-4 lg:grid-cols-3">
          <Card title="Scan completion" badge="Coming soon" className="lg:col-span-2">
            <div className="mb-3 flex items-end justify-between">
              <p className="text-5xl font-bold text-text">—%</p>
              <p className="text-sm text-mute">Roads maps fully identified</p>
            </div>
            <Bar value={null} />
            <div className="mt-6 grid grid-cols-2 gap-4 sm:grid-cols-4">
              <Stat label="Roads maps scanned" value="—" />
              <Stat label="Open portals" value="—" />
              <Stat label="Unidentified (????)" value="—" />
              <Stat label="Mapped today" value="—" />
            </div>
          </Card>

          <Card title="Your progress" badge="Coming soon">
            <div className="mb-3 flex items-baseline justify-between">
              <p className="text-3xl font-bold text-text">Level —</p>
              <p className="text-sm text-mute">— XP</p>
            </div>
            <Bar value={null} />
            <p className="mt-3 text-sm text-mute">
              Every portal you map earns XP. Climb the leaderboard by scanning the Roads with the client.
            </p>
          </Card>

          <Card title="Leaderboard" badge="Coming soon" className="lg:col-span-3">
            <table className="w-full text-left text-sm">
              <thead className="text-mute">
                <tr className="border-b border-line">
                  <th className="py-2 pr-4 font-medium">Rank</th>
                  <th className="py-2 pr-4 font-medium">Player</th>
                  <th className="py-2 pr-4 font-medium">Level</th>
                  <th className="py-2 pr-4 font-medium">Portals mapped</th>
                  <th className="py-2 text-right font-medium">XP</th>
                </tr>
              </thead>
              <tbody>
                {[1, 2, 3, 4, 5].map((rank) => (
                  <tr key={rank} className="border-b border-line/50 last:border-0">
                    <td className="py-3 pr-4 text-mute">#{rank}</td>
                    <td className="py-3 pr-4">
                      <span className="inline-block h-3 w-32 rounded bg-ink-700" />
                    </td>
                    <td className="py-3 pr-4 text-mute">—</td>
                    <td className="py-3 pr-4 text-mute">—</td>
                    <td className="py-3 text-right text-mute">—</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
        </div>
      </main>
    </AppShell>
  );
}
