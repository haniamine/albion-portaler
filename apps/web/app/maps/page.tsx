import type { Metadata } from "next";
import { redirect } from "next/navigation";
import MapSearchPage from "@/components/MapSearchPage";
import { hasSiteAccess } from "@/lib/auth";

export const metadata: Metadata = {
  title: "Map search · Albion Portaler"
};

export default async function MapsPage() {
  if (!(await hasSiteAccess())) redirect("/access?next=/maps");

  return <MapSearchPage />;
}
