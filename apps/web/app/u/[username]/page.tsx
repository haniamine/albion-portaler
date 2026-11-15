import type { Metadata } from "next";
import { notFound, redirect } from "next/navigation";
import ProfileView from "@/components/ProfileView";
import { findUserByName } from "@/lib/accounts";
import { getCurrentUser, hasSiteAccess } from "@/lib/auth";

type Props = { params: Promise<{ username: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { username } = await params;
  return { title: `${decodeURIComponent(username)} · Albion Portaler` };
}

// A player's public page (the leaderboard will link here). No email.
export default async function UserPage({ params }: Props) {
  const { username } = await params;
  if (!(await hasSiteAccess())) redirect(`/access?next=/u/${encodeURIComponent(username)}`);

  const user = await findUserByName(decodeURIComponent(username));
  if (!user) notFound();
  const viewer = await getCurrentUser();

  return <ProfileView user={user} isOwn={viewer?.id === user.id} />;
}
