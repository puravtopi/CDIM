-- ============================================================
-- Migration 004 — Add RuleType and RuleConfig columns
-- Safe to re-run (uses IF NOT EXISTS pattern via IGNORE)
-- ============================================================

ALTER TABLE PackageValidationRules
    ADD COLUMN IF NOT EXISTS RuleType   VARCHAR(50)   NOT NULL DEFAULT 'required'
        COMMENT 'required | no_duplicate | formula | regex | range | date_format'
        AFTER RuleKey,
    ADD COLUMN IF NOT EXISTS RuleConfig TEXT          NOT NULL DEFAULT '{}'
        COMMENT 'JSON: type-specific config (field, pattern, expression, etc.)'
        AFTER RuleType;

-- Back-fill seed rules with meaningful types and configs
UPDATE PackageValidationRules SET
    RuleType   = 'required',
    RuleConfig = '{"field":"SSN","message":"Active records must have a valid SSN"}'
WHERE RuleKey = 'require_ssn_active'   AND RuleConfig = '{}';

UPDATE PackageValidationRules SET
    RuleType   = 'date_format',
    RuleConfig = '{"field":"DateOfBirth,EffectiveDate,TermDate","format":"YYYY-MM-DD","message":"Date must be in YYYY-MM-DD format"}'
WHERE RuleKey = 'enforce_date_format'  AND RuleConfig = '{}';

UPDATE PackageValidationRules SET
    RuleType   = 'no_duplicate',
    RuleConfig = '{"field":"SSN","message":"SSN must be unique within the file"}'
WHERE RuleKey = 'duplicate_ssn_check'  AND RuleConfig = '{}';

UPDATE PackageValidationRules SET
    RuleType   = 'regex',
    RuleConfig = '{"field":"Status","pattern":"^(A|I|T|C|S)$","message":"Status must be A, I, T, C or S"}'
WHERE RuleKey = 'validate_status_values' AND RuleConfig = '{}';

UPDATE PackageValidationRules SET
    RuleType   = 'required',
    RuleConfig = '{"field":"MemberID","message":"MemberID is required for every record"}'
WHERE RuleKey = 'require_manifest_count' AND RuleConfig = '{}';
