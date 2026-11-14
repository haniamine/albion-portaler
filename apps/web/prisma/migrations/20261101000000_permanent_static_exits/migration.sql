ALTER TABLE "connections" ADD COLUMN "permanent" BOOLEAN NOT NULL DEFAULT false;

-- Existing non-Roads connections are walked static exits. Keep them on the map.
UPDATE "connections"
SET "permanent" = true
WHERE "zone_a" NOT LIKE 'TNL-%' AND "zone_b" NOT LIKE 'TNL-%';
