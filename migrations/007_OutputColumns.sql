-- Migration 007: Package Output Columns
-- Creates the PackageOutputColumns table to store output column definitions
-- and their mapping configuration per client package.

CREATE TABLE IF NOT EXISTS PackageOutputColumns (
    OutputColumnId   INT            AUTO_INCREMENT PRIMARY KEY,
    ClientPackageId  INT            NOT NULL,
    SortOrder        INT            NOT NULL DEFAULT 0,
    OutputColumnName VARCHAR(200)   NOT NULL,
    ColumnType       VARCHAR(50)    NOT NULL DEFAULT 'Text',
    SourceField      VARCHAR(200)   NOT NULL DEFAULT '',
    ConversionConfig JSON           NOT NULL DEFAULT ('{}'),
    IsActive         TINYINT(1)     NOT NULL DEFAULT 1,
    CreatedAt        DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt        DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CONSTRAINT fk_poc_package
        FOREIGN KEY (ClientPackageId)
        REFERENCES ClientPackages(ClientPackageId)
        ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS idx_poc_package_sort
    ON PackageOutputColumns (ClientPackageId, SortOrder);
