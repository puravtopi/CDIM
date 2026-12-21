-- ============================================================
-- Migration 004 — Add RuleType and RuleConfig columns
-- Safe to re-run: wrapped in a procedure that checks first
-- ============================================================

-- Add RuleType column (skip if already exists)
SET @col_exists = (
    SELECT COUNT(*) FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME   = 'PackageValidationRules'
      AND COLUMN_NAME  = 'RuleType'
);

SET @sql = IF(@col_exists = 0,
    "ALTER TABLE PackageValidationRules ADD COLUMN RuleType VARCHAR(50) NOT NULL DEFAULT 'required' COMMENT 'required | no_duplicate | formula | regex | range | date_format' AFTER RuleKey",
    "SELECT 'RuleType column already exists — skipped' AS info"
);
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- Add RuleConfig column (skip if already exists)
SET @col_exists2 = (
    SELECT COUNT(*) FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME   = 'PackageValidationRules'
      AND COLUMN_NAME  = 'RuleConfig'
);

SET @sql2 = IF(@col_exists2 = 0,
    "ALTER TABLE PackageValidationRules ADD COLUMN RuleConfig TEXT NOT NULL DEFAULT '{}' COMMENT 'JSON blob: field, pattern, expression, tolerance, format, min, max, message' AFTER RuleType",
    "SELECT 'RuleConfig column already exists — skipped' AS info"
);
PREPARE stmt2 FROM @sql2;
EXECUTE stmt2;
DEALLOCATE PREPARE stmt2;

-- ============================================================
-- Back-fill: set RuleType + RuleConfig on the 7 seeded defaults
-- (UPDATE is idempotent — safe to re-run)
-- ============================================================

UPDATE PackageValidationRules SET
    RuleType   = 'required',
    RuleConfig = '{"field":"MemberID,LastName,FirstName","message":"Required fields must not be empty"}'
WHERE RuleKey = 'required_fields';

UPDATE PackageValidationRules SET
    RuleType   = 'no_duplicate',
    RuleConfig = '{"field":"MemberID","message":"Duplicate MemberID found in file"}'
WHERE RuleKey = 'no_duplicate_member_id';

UPDATE PackageValidationRules SET
    RuleType   = 'no_duplicate',
    RuleConfig = '{"field":"SSN","message":"Duplicate SSN found in file"}'
WHERE RuleKey = 'no_duplicate_ssn';

UPDATE PackageValidationRules SET
    RuleType   = 'date_format',
    RuleConfig = '{"field":"DateOfBirth","format":"MM/dd/yyyy","message":"DateOfBirth must be in MM/dd/yyyy format"}'
WHERE RuleKey = 'valid_date_of_birth';

UPDATE PackageValidationRules SET
    RuleType   = 'regex',
    RuleConfig = '{"field":"Status","pattern":"^(A|I|T|C|S)$","message":"Status must be A, I, T, C or S"}'
WHERE RuleKey = 'valid_status_code';

UPDATE PackageValidationRules SET
    RuleType   = 'regex',
    RuleConfig = '{"field":"SSN","pattern":"^\\\\d{9}$","message":"SSN must be exactly 9 digits"}'
WHERE RuleKey = 'ssn_format';

UPDATE PackageValidationRules SET
    RuleType   = 'formula',
    RuleConfig = '{"fields":"TotalPremium,EmployerPremium,EmployeePremium","expression":"TotalPremium = EmployerPremium + EmployeePremium","tolerance":"0.01","message":"Premium totals do not balance"}'
WHERE RuleKey = 'premium_calculation';

SELECT 'Migration 004 complete' AS result;
