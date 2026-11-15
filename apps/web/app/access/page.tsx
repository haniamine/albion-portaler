import type { Metadata } from "next";
import Link from "next/link";
import { AuthCard } from "@/components/AuthForms";
import { enterAccessKey } from "@/lib/auth-actions";

export const metadata: Metadata = {
  title: "Access key · Albion Portaler"
};

// Shown when the site is locked with PORTALER_ACCESS_KEY and the visitor is not signed in.
export default async function AccessPage({ searchParams }: { searchParams: Promise<{ error?: string; next?: string }> }) {
  const { error, next } = await searchParams;

  return (
    <AuthCard
      title="Access key"
      footer={
        <>
          Have an account?{" "}
          <Link href={`/login${next ? `?next=${encodeURIComponent(next)}` : ""}`} className="text-brand hover:underline">
            Sign in
          </Link>
        </>
      }
    >
      <form action={enterAccessKey} className="space-y-4">
        <input type="hidden" name="next" value={next ?? "/"} />
        <p className="text-sm text-mute">This map is private. Enter the access key to open it.</p>
        <input
          name="key"
          type="password"
          aria-label="Access key"
          autoFocus
          required
          className="w-full rounded-md border border-line bg-ink-950 px-3 py-2 outline-none focus:border-brand"
        />
        {error ? <p className="text-sm text-red-400">That key is not valid.</p> : null}
        <button
          type="submit"
          className="w-full rounded-md bg-brand px-3 py-2 font-medium text-ink-950 hover:brightness-110"
        >
          Open map
        </button>
      </form>
    </AuthCard>
  );
}
