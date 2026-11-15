import type { Metadata } from "next";
import { redirect } from "next/navigation";
import StatsPage from "@/components/StatsPage";
import { hasSiteAccess } from "@/lib/auth";

export const metadata: Metadata = {
  title: "Statistics · Albion Portaler"
};

export default async function Stats() {
  if (!(await hasSiteAccess())) redirect("/access?next=/stats");

  return <StatsPage />;
}
