import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";
import { errorResponse } from "@/lib/http";
import { profileStats, recentScans } from "@/lib/scans";

export const dynamic = "force-dynamic";

// The signed-in player's profile and scan statistics (the desktop client's Profile page).
export async function GET(request: NextRequest) {
  const { user } = await authorize(request);
  if (!user) return errorResponse(401, "Sign in to see your profile.");

  const [stats, scans] = await Promise.all([profileStats(user.id), recentScans(user.id, 20)]);
  return NextResponse.json({
    user: { username: user.username, avatarUrl: user.avatarUrl, createdAt: user.createdAt.toISOString() },
    stats: {
      total: stats.total,
      walk: stats.byKind.walk,
      tooltip: stats.byKind.tooltip,
      minimap: stats.byKind.minimap,
      maps: stats.maps,
      characters: stats.characters,
      lastScanAt: stats.lastScanAt?.toISOString() ?? null
    },
    recentScans: scans.map((scan) => ({ ...scan, observedAt: scan.observedAt.toISOString() }))
  });
}
