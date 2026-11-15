import { NextResponse, type NextRequest } from "next/server";
import { authorize } from "@/lib/auth";

// The signed-in player of a browser cookie or client token: { user: { username } | null }.
export async function GET(request: NextRequest) {
  const { user } = await authorize(request);
  return NextResponse.json({ user: user ? { username: user.username } : null });
}
