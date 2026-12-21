-- ============================================================
-- Migration 003 — PackageValidationRules
-- Admin-configurable validation rules per client package.
-- Run once after 002_ClientPackages.sql.
-- ============================================================

CREATE TABLE IF NOT EXISTS PackageValidationRules (
    RuleId          INT          AUTO_INCREMENT PRIMARY KEY,
    ClientPackageId INT          NOT NULL,
    RuleName        VARCHAR(200) NOT NULL,
    Description     VARCHAR(500) NOT NULL DEFAULT '',
    RuleKey         VARCHAR(100) NOT NULL DEFAULT '',   -- machine-readable slug
    IsActive        TINYINT(1)   NOT NULL DEFAULT 1,
    SortOrder       INT          NOT NULL DEFAULT 0,
    CreatedAt       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP
                                          ON UPDATE CURRENT_TIMESTAMP,

    FOREIGN KEY (ClientPackageId)
        REFERENCES ClientPackages(ClientPackageId)
        ON DELETE CASCADE
        ON UPDATE CASCADE,

    INDEX IX_PVR_Package   (ClientPackageId),
    INDEX IX_PVR_Active    (ClientPackageId, IsActive),
    -- Prevent duplicate RuleKey per package
    UNIQUE KEY UQ_PVR_Key  (ClientPackageId, RuleKey)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;


-- ── Seed default rules for every existing package ────────────────────────
-- Uses INSERT IGNORE so re-running is safe.
INSERT IGNORE INTO PackageValidationRules
    (ClientPackageId, RuleName, Description, RuleKey, IsActive, SortOrder)
SELECT
    cp.ClientPackageId,
    r.RuleName, r.Description, r.RuleKey, r.IsActive, r.SortOrder
FROM ClientPackages cp
CROSS JOIN (
    SELECT 'Require SSN for Active Records'
               AS RuleName,
           'Records marked active must include a valid Social Security Number'
               AS Description,
           'require_ssn_active'   AS RuleKey,
           1                      AS IsActive,
           10                     AS SortOrder
    UNION ALL
    SELECT 'Enforce Date Format',
           'All date fields must conform to the configured date format (YYYY-MM-DD)',
           'enforce_date_format', 1, 20
    UNION ALL
    SELECT 'Duplicate SSN Check',
           'Reject records where the same SSN appears more than once in a file',
           'duplicate_ssn_check', 1, 30
    UNION ALL
    SELECT 'Validate Status Values',
           'Status codes must match the allowed values list',
           'validate_status_values', 1, 40
    UNION ALL
    SELECT 'Auto-Map Status Values',
           'Automatically translate known status variants to canonical values',
           'auto_map_status', 0, 50
    UNION ALL
    SELECT 'Require Manifest Count',
           'File record count must match the manifest row count',
           'require_manifest_count', 1, 60
    UNION ALL
    SELECT 'Allow Partial Delivery',
           'Process files with errors below the threshold rather than rejecting the entire file',
           'allow_partial_delivery', 0, 70
) r;
