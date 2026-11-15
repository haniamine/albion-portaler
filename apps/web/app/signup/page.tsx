import type { Metadata } from "next";
import { redirect } from "next/navigation";
import { SignUpForm } from "@/components/AuthForms";
import { getCurrentUser, hasSiteAccess } from "@/lib/auth";

export const metadata: Metadata = {
  title: "Sign up · Albion Portaler"
};

export default async function SignupPage({ searchParams }: { searchParams: Promise<{ next?: string }> }) {
  const { next } = await searchParams;
  const target = next?.startsWith("/") && !next.startsWith("//") ? next : "/";
  if (await getCurrentUser()) redirect(target);
  // With a site access key, only people who have it can create an account.
  if (!(await hasSiteAccess())) redirect("/access?next=/signup");

  return <SignUpForm next={target} />;
}
