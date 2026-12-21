-- 008_LookupTables.sql
-- Lookup tables for the Output & Mapping editor ("Lookup table" output kind).
-- A table translates a value found in the inbound file into the value written
-- to the output. Tables belong to a client package. Safe to run more than once.

CREATE TABLE IF NOT EXISTS LookupTables (
    LookupTableId   INT          NOT NULL AUTO_INCREMENT,
    ClientPackageId INT          NOT NULL,
    TableName       VARCHAR(100) NOT NULL,
    CreatedAt       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (LookupTableId),
    UNIQUE KEY UX_LookupTables_Package_Name (ClientPackageId, TableName)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS LookupTableValues (
    LookupTableValueId INT          NOT NULL AUTO_INCREMENT,
    LookupTableId      INT          NOT NULL,
    FileValue          VARCHAR(500) NOT NULL,
    OutputValue        VARCHAR(500) NOT NULL DEFAULT '',
    SortOrder          INT          NOT NULL DEFAULT 0,
    PRIMARY KEY (LookupTableValueId),
    KEY IX_LookupTableValues_Table (LookupTableId, SortOrder),
    CONSTRAINT FK_LookupTableValues_Table FOREIGN KEY (LookupTableId)
        REFERENCES LookupTables (LookupTableId) ON DELETE CASCADE
) ENGINE=InnoDB;
