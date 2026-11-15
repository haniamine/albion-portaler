import { initials } from "@/lib/account-rules";

// Hue from the username, so a player keeps the same color everywhere.
function hue(username: string): number {
  let hash = 0;
  for (const char of username.toLowerCase()) hash = (hash * 31 + char.charCodeAt(0)) % 360;
  return hash;
}

// The profile picture, or the username's initials in a colored circle.
export default function Avatar({
  username,
  avatarUrl,
  size = 32
}: {
  username: string;
  avatarUrl?: string | null;
  size?: number;
}) {
  if (avatarUrl) {
    // eslint-disable-next-line @next/next/no-img-element -- any URL, no image optimization needed
    return <img src={avatarUrl} alt="" width={size} height={size} className="shrink-0 rounded-full object-cover" />;
  }
  return (
    <span
      aria-hidden
      className="flex shrink-0 select-none items-center justify-center rounded-full font-semibold text-ink-950"
      style={{ width: size, height: size, fontSize: size * 0.4, background: `hsl(${hue(username)} 70% 65%)` }}
    >
      {initials(username)}
    </span>
  );
}
