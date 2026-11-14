import { login } from "./actions";

export default async function LoginPage({ searchParams }: { searchParams: Promise<{ error?: string }> }) {
  const { error } = await searchParams;

  return (
    <main className="flex min-h-full items-center justify-center p-6">
      <form action={login} className="w-full max-w-sm rounded-xl border border-line bg-ink-900 p-6 shadow-2xl">
        <div className="mb-5 flex items-center gap-2">
          <span className="size-3 rounded-full bg-brand shadow-[0_0_12px_var(--color-brand)]" />
          <h1 className="text-lg font-semibold">Albion Portaler</h1>
        </div>
        <label htmlFor="key" className="mb-1.5 block text-sm text-mute">
          Access key
        </label>
        <input
          id="key"
          name="key"
          type="password"
          autoFocus
          required
          className="w-full rounded-md border border-line bg-ink-950 px-3 py-2 outline-none focus:border-brand"
        />
        {error ? <p className="mt-2 text-sm text-red-400">That key is not valid.</p> : null}
        <button
          type="submit"
          className="mt-4 w-full rounded-md bg-brand px-3 py-2 font-medium text-ink-950 hover:brightness-110"
        >
          Open map
        </button>
      </form>
    </main>
  );
}
