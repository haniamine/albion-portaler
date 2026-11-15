"use server";

import { cookies, headers } from "next/headers";
import { redirect } from "next/navigation";
import { checkCredentials, createUser } from "./accounts";
import type { SignupErrors } from "./account-rules";
import {
  ACCESS_COOKIE,
  accessToken,
  createSession,
  deleteSession,
  getAccessKey,
  hasSiteAccess,
  safeEqual,
  SESSION_COOKIE,
  setSessionCookie,
  type SessionUser
} from "./auth";

export type SignInState = { error?: string; username?: string };
export type SignUpState = { errors?: SignupErrors; username?: string; email?: string };

async function isHttps() {
  return (await headers()).get("x-forwarded-proto") === "https";
}

// Only paths of this site, never "//other.site".
function safeNext(value: FormDataEntryValue | null): string {
  const next = typeof value === "string" ? value : "";
  return next.startsWith("/") && !next.startsWith("//") ? next : "/";
}

async function startWebSession(user: SessionUser) {
  const { token, expiresAt } = await createSession(user.id, "web");
  await setSessionCookie(token, expiresAt, await isHttps());
}

export async function signIn(_state: SignInState, formData: FormData): Promise<SignInState> {
  const username = String(formData.get("username") ?? "").trim();
  const password = String(formData.get("password") ?? "");
  const user = username && password ? await checkCredentials(username, password) : null;
  if (!user) return { error: "Wrong username or password.", username };

  await startWebSession(user);
  redirect(safeNext(formData.get("next")));
}

export async function signUp(_state: SignUpState, formData: FormData): Promise<SignUpState> {
  // With a site access key, only people who have it can create an account.
  if (!(await hasSiteAccess())) redirect("/access?next=/signup");

  const input = {
    username: String(formData.get("username") ?? ""),
    email: String(formData.get("email") ?? ""),
    password: String(formData.get("password") ?? ""),
    confirm: String(formData.get("confirm") ?? "")
  };
  const result = await createUser(input);
  if ("errors" in result) return { errors: result.errors, username: input.username, email: input.email };

  await startWebSession(result.user);
  redirect(safeNext(formData.get("next")));
}

export async function signOut() {
  const store = await cookies();
  const token = store.get(SESSION_COOKIE)?.value;
  if (token) await deleteSession(token);
  store.delete(SESSION_COOKIE);
  redirect("/");
}

export async function enterAccessKey(formData: FormData) {
  const key = getAccessKey();
  const next = safeNext(formData.get("next"));
  if (!key) redirect(next);

  const submitted = String(formData.get("key") ?? "").trim();
  if (!safeEqual(submitted, key)) redirect(`/access?error=1&next=${encodeURIComponent(next)}`);

  (await cookies()).set(ACCESS_COOKIE, accessToken(key), {
    httpOnly: true,
    sameSite: "lax",
    secure: await isHttps(),
    path: "/",
    maxAge: 60 * 60 * 24 * 30
  });
  redirect(next);
}
