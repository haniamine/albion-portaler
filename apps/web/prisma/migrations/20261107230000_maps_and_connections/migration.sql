-- Two tables: maps (game data + player edits) and connections (portals, exits and
-- "????" portals). Existing rows are kept. One transaction: all or nothing.

BEGIN;

-- CreateTable
CREATE TABLE "maps" (
    "id" TEXT NOT NULL,
    "name" TEXT NOT NULL,
    "type" TEXT NOT NULL,
    "color" TEXT NOT NULL,
    "deep" BOOLEAN NOT NULL DEFAULT false,
    "exits" TEXT[],
    "tier" INTEGER,
    "quality" TEXT,
    "resources" JSONB,
    "dens" JSONB,
    "chests" JSONB,
    "updated_by" TEXT,
    "updated_at" TIMESTAMP(3) NOT NULL,

    CONSTRAINT "maps_pkey" PRIMARY KEY ("id")
);

-- Every map referenced so far, as a placeholder: the app fills in the game data
-- from data/zones.json on start (lib/maps.ts). Null contents take the game values.
INSERT INTO "maps" ("id", "name", "type", "color", "updated_at")
SELECT "id", "id", '', 'other', CURRENT_TIMESTAMP
FROM (
    SELECT "zone_a" AS "id" FROM "connections"
    UNION SELECT "zone_b" FROM "connections"
    UNION SELECT "zone_id" FROM "unknown_portals"
    UNION SELECT "zone_id" FROM "zone_details"
) AS "referenced";

-- Player edits.
UPDATE "maps" AS m
SET "tier" = d."tier",
    "quality" = d."quality",
    "resources" = d."resources",
    "dens" = d."dens",
    "chests" = d."chests",
    "updated_by" = COALESCE(d."updated_by", 'web'),
    "updated_at" = d."updated_at"
FROM "zone_details" AS d
WHERE d."zone_id" = m."id";

-- Connections: zone_a/zone_b become map ids, permanent becomes kind = 'exit'
-- (exits never close, so they lose their expiry).
DROP INDEX "connections_zone_a_zone_b_key";

ALTER TABLE "connections" RENAME COLUMN "zone_a" TO "map_a_id";
ALTER TABLE "connections" RENAME COLUMN "zone_b" TO "map_b_id";
ALTER TABLE "connections" ALTER COLUMN "map_b_id" DROP NOT NULL,
ADD COLUMN "kind" TEXT NOT NULL DEFAULT 'portal',
ALTER COLUMN "expires_at" DROP NOT NULL,
ALTER COLUMN "times_seen" SET DEFAULT 0,
ALTER COLUMN "source" DROP DEFAULT;

UPDATE "connections" SET "kind" = 'exit', "expires_at" = NULL WHERE "permanent";

ALTER TABLE "connections" DROP COLUMN "permanent",
ALTER COLUMN "kind" DROP DEFAULT;

-- "????" portals become connections without a destination.
INSERT INTO "connections" (
    "id", "kind", "map_a_id", "map_b_id", "size", "expires_at", "expires_known",
    "first_seen_at", "last_seen_at", "times_seen", "source", "reported_by", "created_at", "updated_at"
)
SELECT "id", 'portal', "zone_id", NULL, "size", "expires_at", false,
    "seen_at", "seen_at", 0, 'count', "reported_by", "seen_at", "seen_at"
FROM "unknown_portals";

-- DropTable
DROP TABLE "unknown_portals";

-- DropTable
DROP TABLE "zone_details";

-- CreateIndex
CREATE INDEX "connections_map_b_id_idx" ON "connections"("map_b_id");

-- CreateIndex
CREATE UNIQUE INDEX "connections_map_a_id_map_b_id_key" ON "connections"("map_a_id", "map_b_id");

-- AddForeignKey
ALTER TABLE "connections" ADD CONSTRAINT "connections_map_a_id_fkey" FOREIGN KEY ("map_a_id") REFERENCES "maps"("id") ON DELETE CASCADE ON UPDATE CASCADE;

-- AddForeignKey
ALTER TABLE "connections" ADD CONSTRAINT "connections_map_b_id_fkey" FOREIGN KEY ("map_b_id") REFERENCES "maps"("id") ON DELETE CASCADE ON UPDATE CASCADE;

COMMIT;
