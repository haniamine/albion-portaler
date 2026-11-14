-- CreateTable
CREATE TABLE "connections" (
    "id" UUID NOT NULL,
    "zone_a" TEXT NOT NULL,
    "zone_b" TEXT NOT NULL,
    "size" INTEGER,
    "expires_at" TIMESTAMP(3) NOT NULL,
    "expires_known" BOOLEAN NOT NULL DEFAULT false,
    "first_seen_at" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "last_seen_at" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "times_seen" INTEGER NOT NULL DEFAULT 1,
    "source" TEXT NOT NULL DEFAULT 'client',
    "reported_by" TEXT,
    "created_at" TIMESTAMP(3) NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "updated_at" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "connections_pkey" PRIMARY KEY ("id")
);

-- CreateIndex
CREATE INDEX "connections_expires_at_idx" ON "connections"("expires_at");

-- CreateIndex
CREATE UNIQUE INDEX "connections_zone_a_zone_b_key" ON "connections"("zone_a", "zone_b");
