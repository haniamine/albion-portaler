import type { Metadata } from "next";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import MapSearchPage from "@/components/MapSearchPage";
import { ACCESS_COOKIE, isValidAccessCookie } from "@/lib/auth";

export const metadata: Metadata = {
  title: "Map search · Albion Portaler"
};

export default async function MapsPage() {
  const cookieStore = await cookies();
  if (!isValidAccessCookie(cookieStore.get(ACCESS_COOKIE)?.value)) {
    redirect("/login");
  }

  return <MapSearchPage />;
}
