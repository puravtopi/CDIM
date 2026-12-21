-- ============================================================
-- Migration 005 – ClientPackageSourceFields
-- ============================================================

CREATE TABLE IF NOT EXISTS ClientPackageSourceFields (
    FieldId          INT            NOT NULL AUTO_INCREMENT,
    ClientPackageId  INT            NOT NULL,
    FieldName        VARCHAR(200)   NOT NULL,
    SortOrder        INT            NOT NULL DEFAULT 0,
    CreatedAt        DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt        DATETIME       NOT NULL DEFAULT CURRENT_TIMESTAMP
                                             ON UPDATE CURRENT_TIMESTAMP,

    PRIMARY KEY (FieldId),
    INDEX idx_sf_package (ClientPackageId),
    CONSTRAINT fk_sf_package
        FOREIGN KEY (ClientPackageId)
        REFERENCES ClientPackages (ClientPackageId)
        ON DELETE CASCADE
);
