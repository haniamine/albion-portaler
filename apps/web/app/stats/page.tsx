import type { Metadata } from "next";
import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import StatsPage from "@/components/StatsPage";
import { ACCESS_COOKIE, isValidAccessCookie } from "@/lib/auth";

export const metadata: Metadata = {
  title: "Statistics · Albion Portaler"
};

export default async function Stats() {
  const cookieStore = await cookies();
  if (!isValidAccessCookie(cookieStore.get(ACCESS_COOKIE)?.value)) {
    redirect("/login");
  }

  return <StatsPage />;
}
