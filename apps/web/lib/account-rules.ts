// Sign-up rules, shared by the web form and the API. V1: any non-empty password.

export const USERNAME_PATTERN = /^[A-Za-z0-9_-]{3,24}$/;
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
export const MAX_PASSWORD_LENGTH = 200;

export type SignupInput = { username: string; email: string; password: string; confirm: string };
export type SignupErrors = Partial<Record<keyof SignupInput, string>>;

export function usernameKey(username: string): string {
  return username.trim().toLowerCase();
}

export function normalizeEmail(email: string): string {
  return email.trim().toLowerCase();
}

export function checkSignup(input: SignupInput): SignupErrors {
  const errors: SignupErrors = {};
  if (!USERNAME_PATTERN.test(input.username.trim())) {
    errors.username = "3 to 24 letters, digits, - or _.";
  }
  if (normalizeEmail(input.email).length > 254 || !EMAIL_PATTERN.test(normalizeEmail(input.email))) {
    errors.email = "Enter a valid email address.";
  }
  if (input.password.length === 0) errors.password = "Enter a password.";
  else if (input.password.length > MAX_PASSWORD_LENGTH) errors.password = `At most ${MAX_PASSWORD_LENGTH} characters.`;
  if (input.confirm !== input.password) errors.confirm = "The two passwords are different.";
  return errors;
}

// Two letters for the avatar: "Kaiizer" → "KA", "dark_knight" → "DK".
export function initials(username: string): string {
  const parts = username.split(/[_\-\s]+/).filter(Boolean);
  const letters = parts.length >= 2 ? parts[0][0] + parts[1][0] : username.slice(0, 2);
  return letters.toUpperCase();
}
