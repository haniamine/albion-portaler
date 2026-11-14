-- CreateTable
CREATE TABLE "unknown_portals" (
    "id" UUID NOT NULL,
    "zone_id" TEXT NOT NULL,
    "size" INTEGER,
    "x" DOUBLE PRECISION,
    "y" DOUBLE PRECISION,
    "seen_at" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "expires_at" TIMESTAMP(3) NOT NULL,
    "reported_by" TEXT,

    CONSTRAINT "unknown_portals_pkey" PRIMARY KEY ("id")
);

-- CreateTable
CREATE TABLE "zone_details" (
    "zone_id" TEXT NOT NULL,
    "tier" INTEGER,
    "quality" TEXT,
    "resources" JSONB,
    "dens" JSONB,
    "chests" JSONB,
    "updated_by" TEXT,
    "updated_at" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "zone_details_pkey" PRIMARY KEY ("zone_id")
);

-- CreateIndex
CREATE INDEX "unknown_portals_zone_id_idx" ON "unknown_portals"("zone_id");

-- CreateIndex
CREATE INDEX "unknown_portals_expires_at_idx" ON "unknown_portals"("expires_at");
