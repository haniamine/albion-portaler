"use server";

import { cookies, headers } from "next/headers";
import { redirect } from "next/navigation";
import { ACCESS_COOKIE, accessToken, getAccessKey, safeEqual } from "@/lib/auth";

export async function login(formData: FormData) {
  const key = getAccessKey();
  if (!key) redirect("/");

  const submitted = String(formData.get("key") ?? "").trim();
  if (!safeEqual(submitted, key)) redirect("/login?error=1");

  const isHttps = (await headers()).get("x-forwarded-proto") === "https";
  (await cookies()).set(ACCESS_COOKIE, accessToken(key), {
    httpOnly: true,
    sameSite: "lax",
    secure: isHttps,
    path: "/",
    maxAge: 60 * 60 * 24 * 30
  });

  redirect("/");
}
