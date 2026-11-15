import type { Metadata } from "next";
import type { ReactNode } from "react";
import AppShell from "@/components/AppShell";
import { getCurrentUser } from "@/lib/auth";
import "./globals.css";

export const metadata: Metadata = {
  title: "Albion Portaler",
  description: "Shared Avalonian Roads map, filled automatically by the Albion Portaler Client."
};

export default async function RootLayout({ children }: { children: ReactNode }) {
  const user = await getCurrentUser();

  return (
    <html lang="en">
      <body className="antialiased">
        <AppShell user={user ? { username: user.username, avatarUrl: user.avatarUrl } : null}>{children}</AppShell>
      </body>
    </html>
  );
}
