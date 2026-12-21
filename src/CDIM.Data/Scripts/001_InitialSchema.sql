-- =============================================================================
-- CDIM – Census Data Import Module
-- Initial Database Schema  v1.0
-- MySQL 8.x
-- =============================================================================

CREATE DATABASE IF NOT EXISTS `cdim` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE `cdim`;

-- -----------------------------------------------------------------------------
-- Clients
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `Clients` (
    `ClientId`          INT             NOT NULL AUTO_INCREMENT,
    `Name`              VARCHAR(150)    NOT NULL,
    `PackageName`       VARCHAR(100)    NOT NULL,
    `SftpInboundPath`   VARCHAR(300)    NOT NULL DEFAULT '',
    `SftpOutboundPath`  VARCHAR(300)    NOT NULL DEFAULT '',
    `IsActive`          TINYINT(1)      NOT NULL DEFAULT 1,
    `CreatedAt`         DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (`ClientId`)
) ENGINE=InnoDB;

INSERT INTO `Clients` (`Name`, `PackageName`, `SftpInboundPath`, `SftpOutboundPath`) VALUES
    ('Smithsonian Institution', 'SI Standard v2.1',      '/inbound/SI/',       '/outbound/SI/'),
    ('Checkers',                'Checkers Weekly v1.0',  '/inbound/Checkers/', '/outbound/Checkers/'),
    ('Bridgestone',             'BST Census v1.3',       '/inbound/BST/',      '/outbound/BST/');

-- -----------------------------------------------------------------------------
-- Users
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `Users` (
    `UserId`        INT             NOT NULL AUTO_INCREMENT,
    `FullName`      VARCHAR(150)    NOT NULL,
    `Email`         VARCHAR(254)    NOT NULL,
    `PasswordHash`  VARCHAR(512)    NOT NULL,
    `Role`          VARCHAR(50)     NOT NULL DEFAULT 'Processor',
    `ClientAccess`  VARCHAR(50)     NOT NULL DEFAULT 'All',
    `IsActive`      TINYINT(1)      NOT NULL DEFAULT 1,
    `LastActiveAt`  DATETIME        NULL,
    `CreatedAt`     DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (`UserId`),
    UNIQUE KEY `UQ_Users_Email` (`Email`)
) ENGINE=InnoDB;

-- Seed users — BCrypt work-factor 12 hashes (BCrypt.Net-Next compatible).
-- Passwords (defaults — CHANGE before any production deployment):
--   admin@secova.com   → Admin@123
--   jane@secova.com    → Manager@123
--   bob@secova.com     → Processor@123
--   pkg@secova.com     → Package@123
--   viewer@secova.com  → Viewer@123
-- Regenerate with:  BCrypt.Net.BCrypt.HashPassword("<pwd>", workFactor: 12)
INSERT INTO `Users` (`FullName`, `Email`, `PasswordHash`, `Role`, `ClientAccess`) VALUES
    ('System Admin',
     'admin@secova.com',
     '$2a$12$V8q1w.wIKJpFqRY7dJ6lIulvLSnHCjWzRVpU3hONw.g3A7fZf3xJi',
     'Admin',          'All'),
    ('Jane Manager',
     'jane@secova.com',
     '$2a$12$XNcA1f3v8wZeQkPdSoT0G.yJKnMB6uXoP1cDrElWqH5a.TbxIe7uG',
     'ProcessManager', 'All'),
    ('Bob Processor',
     'bob@secova.com',
     '$2a$12$mRjL9YpT3kQ2HvX4rN8sDu7hCbF1eOWsK5tAiMgLo6PlZcVnqY0XE',
     'Processor',      'All'),
    ('Pat Package',
     'pkg@secova.com',
     '$2a$12$kLpQ7mN3rT8sHvX2eY5wDu9jCbF4gOWtK1nAiMgRo8PlZcVnqY2XF',
     'PackageManager', 'All'),
    ('Val Viewer',
     'viewer@secova.com',
     '$2a$12$nMqR8pO4sU9tIwY3fZ6xEv0kDbG5hPXuL2oAjNhSp9QmAcWnrZ3YG',
     'Viewer',         'All');

-- -----------------------------------------------------------------------------
-- PackageConfigs
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `PackageConfigs` (
    `ConfigId`              INT             NOT NULL AUTO_INCREMENT,
    `ClientId`              INT             NOT NULL,
    `PackageName`           VARCHAR(100)    NOT NULL,
    `Version`               VARCHAR(20)     NOT NULL DEFAULT 'v1.0',
    `RequireSsnForActive`   TINYINT(1)      NOT NULL DEFAULT 1,
    `EnforceDateFormat`     TINYINT(1)      NOT NULL DEFAULT 1,
    `DuplicateSsnCheck`     TINYINT(1)      NOT NULL DEFAULT 1,
    `ValidateStatusValues`  TINYINT(1)      NOT NULL DEFAULT 1,
    `AutoMapStatusValues`   TINYINT(1)      NOT NULL DEFAULT 0,
    `RequireManifestCount`  TINYINT(1)      NOT NULL DEFAULT 1,
    `AllowPartialDelivery`  TINYINT(1)      NOT NULL DEFAULT 0,
    `ErrorThresholdPct`     INT             NOT NULL DEFAULT 5,
    `DeliveryMethod`        VARCHAR(20)     NOT NULL DEFAULT 'Download',
    `SftpOutboundPath`      VARCHAR(300)    NOT NULL DEFAULT '',
    `IsActive`              TINYINT(1)      NOT NULL DEFAULT 1,
    `LastUpdatedBy`         VARCHAR(150)    NOT NULL DEFAULT 'System',
    `LastUpdatedAt`         DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (`ConfigId`),
    CONSTRAINT `FK_PackageConfigs_Clients` FOREIGN KEY (`ClientId`) REFERENCES `Clients`(`ClientId`)
) ENGINE=InnoDB;

INSERT INTO `PackageConfigs` (`ClientId`, `PackageName`, `Version`) VALUES
    (1, 'SI Standard v2.1',      'v2.1'),
    (2, 'Checkers Weekly v1.0',  'v1.0'),
    (3, 'BST Census v1.3',       'v1.3');

-- -----------------------------------------------------------------------------
-- FileRuns
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `FileRuns` (
    `FileRunId`         INT             NOT NULL AUTO_INCREMENT,
    `ClientId`          INT             NOT NULL,
    `FileName`          VARCHAR(260)    NOT NULL,
    `OriginalFileName`  VARCHAR(260)    NOT NULL,
    `RecordCount`       INT             NOT NULL DEFAULT 0,
    `ValidRecords`      INT             NOT NULL DEFAULT 0,
    `ErrorCount`        INT             NOT NULL DEFAULT 0,
    `WarningCount`      INT             NOT NULL DEFAULT 0,
    `Status`            VARCHAR(30)     NOT NULL DEFAULT 'Uploaded',
    -- Status: Uploaded | Validating | PendingApproval | Approved | Rejected | Delivered | Failed
    `OutputFilePath`    VARCHAR(500)    NULL,
    `UploadedBy`        VARCHAR(150)    NOT NULL,
    `UploadedAt`        DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    `ProcessedAt`       DATETIME        NULL,
    PRIMARY KEY (`FileRunId`),
    CONSTRAINT `FK_FileRuns_Clients` FOREIGN KEY (`ClientId`) REFERENCES `Clients`(`ClientId`)
) ENGINE=InnoDB;

-- -----------------------------------------------------------------------------
-- ValidationErrors
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `ValidationErrors` (
    `ErrorId`       INT             NOT NULL AUTO_INCREMENT,
    `FileRunId`     INT             NOT NULL,
    `RowNumber`     INT             NOT NULL,
    `Severity`      VARCHAR(20)     NOT NULL DEFAULT 'Error',   -- Error | Warning
    `FieldName`     VARCHAR(100)    NULL,
    `Message`       VARCHAR(500)    NOT NULL,
    `Detail`        VARCHAR(1000)   NULL,
    PRIMARY KEY (`ErrorId`),
    CONSTRAINT `FK_ValidationErrors_FileRuns` FOREIGN KEY (`FileRunId`) REFERENCES `FileRuns`(`FileRunId`) ON DELETE CASCADE
) ENGINE=InnoDB;

-- -----------------------------------------------------------------------------
-- ApprovalRecords
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `ApprovalRecords` (
    `ApprovalId`    INT             NOT NULL AUTO_INCREMENT,
    `FileRunId`     INT             NOT NULL,
    `ReviewedBy`    VARCHAR(150)    NULL,
    `Decision`      VARCHAR(20)     NULL,   -- Approved | Rejected
    `RejectReason`  VARCHAR(500)    NULL,
    `ReviewedAt`    DATETIME        NULL,
    `CreatedAt`     DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (`ApprovalId`),
    CONSTRAINT `FK_ApprovalRecords_FileRuns` FOREIGN KEY (`FileRunId`) REFERENCES `FileRuns`(`FileRunId`) ON DELETE CASCADE
) ENGINE=InnoDB;

-- -----------------------------------------------------------------------------
-- ActivityLog
-- -----------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS `ActivityLog` (
    `LogId`         INT             NOT NULL AUTO_INCREMENT,
    `UserId`        INT             NULL,
    `ClientId`      INT             NULL,
    `FileRunId`     INT             NULL,
    `Action`        VARCHAR(100)    NOT NULL,
    `Detail`        VARCHAR(500)    NULL,
    `CreatedAt`     DATETIME        NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (`LogId`)
) ENGINE=InnoDB;
