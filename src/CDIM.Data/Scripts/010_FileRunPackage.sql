-- 010_FileRunPackage.sql
-- Links each processed file to the client package it was uploaded under,
-- so the Dashboard can filter Recent Processing Activities by package.
-- MySQL / MariaDB.
ALTER TABLE FileRuns ADD COLUMN ClientPackageId INT NULL;
CREATE INDEX IX_FileRuns_Client_Package ON FileRuns (ClientId, ClientPackageId, UploadedAt);
