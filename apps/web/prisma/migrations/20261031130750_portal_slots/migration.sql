-- AlterTable
ALTER TABLE "connections" ADD COLUMN     "slots_left" INTEGER,
ADD COLUMN     "slots_seen_at" TIMESTAMP(3);
