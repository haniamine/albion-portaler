import { redirect } from "next/navigation";
import PortalerApp from "@/components/PortalerApp";
import { hasSiteAccess } from "@/lib/auth";

export default async function HomePage() {
  if (!(await hasSiteAccess())) redirect("/access?next=/");

  return <PortalerApp />;
}
