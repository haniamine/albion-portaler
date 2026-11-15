"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { createContext, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { signOut } from "@/lib/auth-actions";
import Avatar from "./Avatar";

export type ShellUser = { username: string; avatarUrl: string | null };

// What pages share with the layout: the left part of the header (HeaderSlot) and the
// route panel of the map page, which the sidebar opens from any page.
type Shell = {
  slot: HTMLElement | null;
  routeOpen: boolean;
  setRouteOpen: (open: boolean) => void;
};

const ShellContext = createContext<Shell>({ slot: null, routeOpen: false, setRouteOpen: () => {} });

export function useShell() {
  return useContext(ShellContext);
}

// Renders its children in the left part of the header, e.g. the map's zone search.
export function HeaderSlot({ children }: { children: ReactNode }) {
  const { slot } = useShell();
  return slot ? createPortal(children, slot) : null;
}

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

function AccountMenu({ user }: { user: ShellUser | null }) {
  const pathname = usePathname();
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);

  useEffect(() => setOpen(false), [pathname]);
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

  if (!user) {
    const next = ["/login", "/signup", "/access"].includes(pathname) ? "" : `?next=${encodeURIComponent(pathname)}`;
    return (
      <div className="flex shrink-0 items-center gap-2 text-sm font-medium">
        <Link href={`/login${next}`} className="rounded-md px-3 py-1.5 text-mute hover:text-text">
          Sign in
        </Link>
        <Link href={`/signup${next}`} className="rounded-md bg-brand px-3 py-1.5 text-ink-950 hover:brightness-110">
          Sign up
        </Link>
      </div>
    );
  }

  return (
    <div ref={rootRef} className="relative shrink-0">
      <button
        type="button"
        onClick={() => setOpen(!open)}
        className="flex items-center rounded-full ring-brand/60 hover:ring-2 focus-visible:ring-2"
        aria-label={`Account of ${user.username}`}
        aria-expanded={open}
      >
        <Avatar username={user.username} avatarUrl={user.avatarUrl} />
      </button>
      {open ? (
        <div className="absolute right-0 top-full z-50 mt-2 w-52 rounded-lg border border-line bg-ink-900 p-1 shadow-2xl">
          <p className="truncate px-3 py-2 text-sm">
            Signed in as <span className="font-semibold">{user.username}</span>
          </p>
          <div className="my-1 border-t border-line" />
          <Link href="/profile" className="block rounded-md px-3 py-2 text-sm text-mute hover:bg-ink-800 hover:text-text">
            My profile
          </Link>
          <form action={signOut}>
            <button
              type="submit"
              className="w-full rounded-md px-3 py-2 text-left text-sm text-mute hover:bg-ink-800 hover:text-text"
            >
              Sign out
            </button>
          </form>
        </div>
      ) : null}
    </div>
  );
}

// The layout of every page: the sidebar on the left, then a header whose left part each
// page fills (HeaderSlot) and whose right part is always the account.
export default function AppShell({ user, children }: { user: ShellUser | null; children: ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const [slot, setSlot] = useState<HTMLElement | null>(null);
  const [routeOpen, setRouteOpen] = useState(false);
  const onMap = pathname === "/";

  const toggleRoute = () => {
    if (onMap) {
      setRouteOpen(!routeOpen);
    } else {
      setRouteOpen(true);
      router.push("/");
    }
  };

  return (
    <ShellContext.Provider value={{ slot, routeOpen, setRouteOpen }}>
      <div className="flex h-full">
        <nav className="flex w-14 shrink-0 flex-col gap-1 border-r border-line bg-ink-900 px-2 pb-2 lg:w-52">
          <Link href="/" className="mb-2 flex h-14 items-center gap-2 px-2" title="Albion Portaler">
            <span className="size-3 shrink-0 rounded-full bg-brand shadow-[0_0_12px_var(--color-brand)]" />
            <span className="hidden font-semibold tracking-tight lg:inline">Albion Portaler</span>
          </Link>
          <NavItem icon="map" label="Map" href="/" active={onMap} />
          <NavItem icon="maps" label="Search maps" href="/maps" active={pathname === "/maps"} />
          <NavItem icon="route" label="Route" onClick={toggleRoute} active={onMap && routeOpen} />
          <NavItem icon="stats" label="Statistics" href="/stats" active={pathname === "/stats"} />
        </nav>
        <div className="flex min-w-0 flex-1 flex-col">
          <header className="flex h-14 shrink-0 items-center gap-4 border-b border-line bg-ink-900 px-4">
            <div ref={setSlot} className="flex min-w-0 flex-1 items-center gap-x-6" />
            <AccountMenu user={user} />
          </header>
          <div className="min-h-0 flex-1 overflow-y-auto">{children}</div>
        </div>
      </div>
    </ShellContext.Provider>
  );
}
