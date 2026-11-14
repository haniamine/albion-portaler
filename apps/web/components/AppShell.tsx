"use client";

import Link from "next/link";
import type { ReactNode } from "react";

export type AppPage = "map" | "maps" | "stats";

const ICONS: Record<"map" | "maps" | "route" | "stats", ReactNode> = {
  map: (
    <>
      <circle cx="6" cy="6" r="2.5" />
      <circle cx="18" cy="8" r="2.5" />
      <circle cx="9" cy="18" r="2.5" />
      <path d="M8.3 7 15.7 7.5M7 8.4l1.4 7.2M16.5 10l-5.6 6.4" />
    </>
  ),
  maps: (
    <>
      <circle cx="11" cy="11" r="7" />
      <path d="m20 20-3.5-3.5" />
    </>
  ),
  route: (
    <>
      <circle cx="6" cy="18" r="2.5" />
      <circle cx="18" cy="6" r="2.5" />
      <path d="M8.5 18H14a3.5 3.5 0 0 0 0-7h-4a3.5 3.5 0 0 1 0-7h5.5" />
    </>
  ),
  stats: <path d="M4 20V10M10 20V4M16 20v-7M22 20H2" />
};

function NavItem({ icon, label, active, href, onClick }: {
  icon: keyof typeof ICONS;
  label: string;
  active: boolean;
  href?: string;
  onClick?: () => void;
}) {
  const className = `flex items-center gap-3 rounded-md px-3 py-2 text-sm leading-5 font-medium ${
    active ? "bg-brand/10 text-brand" : "text-mute hover:bg-ink-800 hover:text-text"
  }`;
  const content = (
    <>
      <svg viewBox="0 0 24 24" className="size-5 shrink-0" fill="none" stroke="currentColor" strokeWidth="2">
        {ICONS[icon]}
      </svg>
      <span className="hidden lg:inline">{label}</span>
    </>
  );
  return href ? (
    <Link href={href} className={className} title={label}>
      {content}
    </Link>
  ) : (
    <button type="button" onClick={onClick} className={`${className} text-left`} title={label} aria-pressed={active}>
      {content}
    </button>
  );
}

// The left navigation shared by every page. On the map page, Route opens and closes the
// route panel; from the other pages it opens the map with the panel open (/?route=1).
export default function AppShell({
  page,
  routeOpen = false,
  onToggleRoute,
  children
}: {
  page: AppPage;
  routeOpen?: boolean;
  onToggleRoute?: () => void;
  children: ReactNode;
}) {
  return (
    <div className="flex h-full">
      <nav className="flex w-14 shrink-0 flex-col gap-1 border-r border-line bg-ink-900 p-2 lg:w-52">
        <Link href="/" className="mb-3 flex items-center gap-2 px-2 py-1.5" title="Albion Portaler">
          <span className="size-3 shrink-0 rounded-full bg-brand shadow-[0_0_12px_var(--color-brand)]" />
          <span className="hidden font-semibold tracking-tight lg:inline">Albion Portaler</span>
        </Link>
        <NavItem icon="map" label="Map" href="/" active={page === "map"} />
        <NavItem icon="maps" label="Search maps" href="/maps" active={page === "maps"} />
        {onToggleRoute ? (
          <NavItem icon="route" label="Route" onClick={onToggleRoute} active={routeOpen} />
        ) : (
          <NavItem icon="route" label="Route" href="/?route=1" active={false} />
        )}
        <NavItem icon="stats" label="Statistics" href="/stats" active={page === "stats"} />
      </nav>
      <div className="min-w-0 flex-1 overflow-y-auto">{children}</div>
    </div>
  );
}
