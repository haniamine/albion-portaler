import type { Metadata } from "next";
import { redirect } from "next/navigation";
import ProfileView from "@/components/ProfileView";
import { getCurrentUser } from "@/lib/auth";

export const metadata: Metadata = {
  title: "My profile · Albion Portaler"
};

export default async function MyProfilePage() {
  const user = await getCurrentUser();
  if (!user) redirect("/login?next=/profile");

  return <ProfileView user={user} isOwn />;
}
