import { Prisma } from "@prisma/client";
import { checkSignup, normalizeEmail, usernameKey, type SignupErrors, type SignupInput } from "./account-rules";
import type { SessionUser } from "./auth";
import { prisma } from "./db";
import { hashPassword, verifyPassword } from "./passwords";

const USER_FIELDS = { id: true, username: true, email: true, avatarUrl: true, createdAt: true } as const;

export async function createUser(input: SignupInput): Promise<{ user: SessionUser } | { errors: SignupErrors }> {
  const errors = checkSignup(input);
  if (Object.keys(errors).length > 0) return { errors };

  const username = input.username.trim();
  const email = normalizeEmail(input.email);
  const taken = await prisma.user.findFirst({
    where: { OR: [{ usernameKey: usernameKey(username) }, { email }] },
    select: { usernameKey: true, email: true }
  });
  if (taken) {
    return {
      errors: taken.usernameKey === usernameKey(username)
        ? { username: "This username is taken." }
        : { email: "An account already uses this email." }
    };
  }

  try {
    const user = await prisma.user.create({
      data: { username, usernameKey: usernameKey(username), email, passwordHash: await hashPassword(input.password) },
      select: USER_FIELDS
    });
    return { user };
  } catch (error) {
    // Two sign-ups with the same name at the same time.
    if (error instanceof Prisma.PrismaClientKnownRequestError && error.code === "P2002") {
      return { errors: { username: "This username or email is already used." } };
    }
    throw error;
  }
}

// The account for a username (any case) and password, or null.
export async function checkCredentials(username: string, password: string): Promise<SessionUser | null> {
  const row = await prisma.user.findUnique({
    where: { usernameKey: usernameKey(username) },
    select: { ...USER_FIELDS, passwordHash: true }
  });
  if (!row || !(await verifyPassword(password, row.passwordHash))) return null;

  const { passwordHash: _, ...user } = row;
  return user;
}

export async function findUserByName(username: string): Promise<SessionUser | null> {
  return prisma.user.findUnique({ where: { usernameKey: usernameKey(username) }, select: USER_FIELDS });
}
