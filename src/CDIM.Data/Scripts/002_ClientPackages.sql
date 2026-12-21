-- ============================================================
-- Migration 002: Introduce ClientPackages table
-- Migrates existing PackageName / SFTP columns from Clients
-- into ClientPackages as default packages, then drops them.
-- ============================================================

-- Step 1: Create the ClientPackages table
-- ------------------------------------------------------------
CREATE TABLE IF NOT EXISTS ClientPackages (
    ClientPackageId  INT           NOT NULL AUTO_INCREMENT,
    ClientId         INT           NOT NULL,
    PackageName      VARCHAR(100)  NOT NULL,
    SftpInboundPath  VARCHAR(500)  NOT NULL DEFAULT '',
    SftpOutboundPath VARCHAR(500)  NOT NULL DEFAULT '',
    IsDefault        TINYINT(1)    NOT NULL DEFAULT 0,
    IsActive         TINYINT(1)    NOT NULL DEFAULT 1,
    CreatedAt        DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (ClientPackageId),
    CONSTRAINT FK_ClientPackages_Clients
        FOREIGN KEY (ClientId) REFERENCES Clients (ClientId)
        ON DELETE RESTRICT ON UPDATE CASCADE,
    INDEX IX_ClientPackages_ClientId (ClientId),
    INDEX IX_ClientPackages_IsDefault (ClientId, IsDefault)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;


-- Step 2: Migrate existing package data from Clients
-- For every client that has a non-empty PackageName, create
-- one default ClientPackage row preserving the client's
-- existing active state.
-- ------------------------------------------------------------
INSERT INTO ClientPackages
    (ClientId, PackageName, SftpInboundPath, SftpOutboundPath, IsDefault, IsActive, CreatedAt)
SELECT
    ClientId,
    COALESCE(NULLIF(TRIM(PackageName), ''), CONCAT('Package_', ClientId)),
    COALESCE(NULLIF(TRIM(SftpInboundPath),  ''), ''),
    COALESCE(NULLIF(TRIM(SftpOutboundPath), ''), ''),
    1,          -- IsDefault
    IsActive,   -- carry client's active state to its package
    CreatedAt
FROM Clients;


-- Step 3: Drop the now-redundant columns from Clients
-- (Run only after confirming the INSERT above is correct.)
-- ------------------------------------------------------------
ALTER TABLE Clients
    DROP COLUMN PackageName,
    DROP COLUMN SftpInboundPath,
    DROP COLUMN SftpOutboundPath;
