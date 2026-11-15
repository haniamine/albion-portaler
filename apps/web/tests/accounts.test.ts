import assert from "node:assert/strict";
import { test } from "node:test";
import { checkSignup, initials, normalizeEmail, usernameKey } from "../lib/account-rules.ts";
import { hashPassword, verifyPassword } from "../lib/passwords.ts";

test("a hashed password verifies, a wrong one does not", async () => {
  const stored = await hashPassword("hunter2");

  assert.match(stored, /^scrypt\$16384\$8\$1\$/);
  assert.equal(await verifyPassword("hunter2", stored), true);
  assert.equal(await verifyPassword("hunter3", stored), false);
  assert.equal(await verifyPassword("hunter2", "not-a-hash"), false);
});

test("the same password gets a different salt each time", async () => {
  assert.notEqual(await hashPassword("a"), await hashPassword("a"));
});

test("sign-up accepts any non-empty password typed twice", () => {
  assert.deepEqual(checkSignup({ username: "Kaiizer", email: "k@example.com", password: "1", confirm: "1" }), {});
});

test("sign-up reports each invalid field", () => {
  const errors = checkSignup({ username: "a b", email: "nope", password: "", confirm: "x" });

  assert.deepEqual(Object.keys(errors).sort(), ["confirm", "email", "password", "username"]);
});

test("usernames and emails are compared ignoring case and spaces", () => {
  assert.equal(usernameKey(" Kaiizer "), "kaiizer");
  assert.equal(normalizeEmail(" Me@Example.COM "), "me@example.com");
});

test("initials take the first letters of two words, else of the name", () => {
  assert.equal(initials("Kaiizer"), "KA");
  assert.equal(initials("dark_knight"), "DK");
  assert.equal(initials("x"), "X");
});
