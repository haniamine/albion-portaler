-- Black zone quality (Outlands quality level Q1 to Q6) from the game data: it is the
-- number of the OPENPVP_BLACK_* zone type. It matched all 267 zones of the DevTrackers
-- season point table (forum thread 154797, 2021) that still exist; the 9 zones added
-- since (castles, rests) and the 18 black passages (no quality) are not in that table.
-- data/zones.json carries the same values, so the start-up sync (lib/maps.ts) keeps them.
-- A quality a player already set is kept, as the sync does.

UPDATE "maps"
SET "quality" = substring("type" FROM '^OPENPVP_BLACK_([1-6])$'),
    "updated_at" = CURRENT_TIMESTAMP
WHERE "type" ~ '^OPENPVP_BLACK_[1-6]$'
  AND NOT ('quality' = ANY("edited_fields"))
  AND "quality" IS DISTINCT FROM substring("type" FROM '^OPENPVP_BLACK_([1-6])$');
