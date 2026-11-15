"use client";

import Link from "next/link";
import { useActionState, type ReactNode } from "react";
import { signIn, signUp, type SignInState, type SignUpState } from "@/lib/auth-actions";

const inputClass =
  "w-full rounded-md border border-line bg-ink-950 px-3 py-2 outline-none focus:border-brand aria-invalid:border-red-400";

export function AuthCard({ title, children, footer }: { title: string; children: ReactNode; footer?: ReactNode }) {
  return (
    <main className="flex min-h-full items-center justify-center p-6">
      <div className="w-full max-w-sm">
        <div className="rounded-xl border border-line bg-ink-900 p-6 shadow-2xl">
          <h1 className="mb-5 text-xl font-semibold">{title}</h1>
          {children}
        </div>
        {footer ? <p className="mt-4 text-center text-sm text-mute">{footer}</p> : null}
      </div>
    </main>
  );
}

function Field({
  label,
  name,
  type = "text",
  error,
  defaultValue,
  autoComplete,
  autoFocus
}: {
  label: string;
  name: string;
  type?: string;
  error?: string;
  defaultValue?: string;
  autoComplete?: string;
  autoFocus?: boolean;
}) {
  return (
    <div>
      <label htmlFor={name} className="mb-1.5 block text-sm text-mute">
        {label}
      </label>
      <input
        id={name}
        name={name}
        type={type}
        required
        defaultValue={defaultValue}
        autoComplete={autoComplete}
        autoFocus={autoFocus}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? `${name}-error` : undefined}
        className={inputClass}
      />
      {error ? (
        <p id={`${name}-error`} className="mt-1 text-sm text-red-400">
          {error}
        </p>
      ) : null}
    </div>
  );
}

function Submit({ pending, children }: { pending: boolean; children: ReactNode }) {
  return (
    <button
      type="submit"
      disabled={pending}
      className="mt-2 w-full rounded-md bg-brand px-3 py-2 font-medium text-ink-950 hover:brightness-110 disabled:opacity-60"
    >
      {children}
    </button>
  );
}

const withNext = (path: string, next: string) => (next !== "/" ? `${path}?next=${encodeURIComponent(next)}` : path);

export function SignInForm({ next }: { next: string }) {
  const [state, action, pending] = useActionState<SignInState, FormData>(signIn, {});
  return (
    <AuthCard
      title="Sign in"
      footer={
        <>
          No account yet?{" "}
          <Link href={withNext("/signup", next)} className="text-brand hover:underline">
            Sign up
          </Link>
        </>
      }
    >
      <form action={action} className="space-y-4">
        <input type="hidden" name="next" value={next} />
        <Field label="Username" name="username" defaultValue={state.username} autoComplete="username" autoFocus />
        <Field label="Password" name="password" type="password" autoComplete="current-password" />
        {state.error ? <p className="text-sm text-red-400">{state.error}</p> : null}
        <Submit pending={pending}>{pending ? "Signing in…" : "Sign in"}</Submit>
      </form>
    </AuthCard>
  );
}

export function SignUpForm({ next }: { next: string }) {
  const [state, action, pending] = useActionState<SignUpState, FormData>(signUp, {});
  const errors = state.errors ?? {};
  return (
    <AuthCard
      title="Create an account"
      footer={
        <>
          Already have an account?{" "}
          <Link href={withNext("/login", next)} className="text-brand hover:underline">
            Sign in
          </Link>
        </>
      }
    >
      <form action={action} className="space-y-4">
        <input type="hidden" name="next" value={next} />
        <Field
          label="Username"
          name="username"
          defaultValue={state.username}
          error={errors.username}
          autoComplete="username"
          autoFocus
        />
        <Field label="Email" name="email" type="email" defaultValue={state.email} error={errors.email} autoComplete="email" />
        <Field label="Password" name="password" type="password" error={errors.password} autoComplete="new-password" />
        <Field label="Confirm password" name="confirm" type="password" error={errors.confirm} autoComplete="new-password" />
        <Submit pending={pending}>{pending ? "Creating…" : "Create account"}</Submit>
      </form>
    </AuthCard>
  );
}
