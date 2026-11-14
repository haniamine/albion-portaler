import { cookies } from "next/headers";
import { redirect } from "next/navigation";
import PortalerApp from "@/components/PortalerApp";
import { ACCESS_COOKIE, isValidAccessCookie } from "@/lib/auth";

export default async function HomePage() {
  const cookieStore = await cookies();
  if (!isValidAccessCookie(cookieStore.get(ACCESS_COOKIE)?.value)) {
    redirect("/login");
  }

  return <PortalerApp />;
}
