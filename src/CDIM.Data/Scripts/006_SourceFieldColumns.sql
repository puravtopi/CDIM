-- ============================================================
-- Migration 006 — Add DataType, IsRequired, MaxLength, FormatPattern
--                 to ClientPackageSourceFields
-- Safe to re-run (uses IF NOT EXISTS / ADD COLUMN IF NOT EXISTS)
-- ============================================================

ALTER TABLE ClientPackageSourceFields
    ADD COLUMN IF NOT EXISTS DataType      VARCHAR(20)   NOT NULL DEFAULT 'String'
        COMMENT 'String | Date | Number | Boolean'
        AFTER FieldName,
    ADD COLUMN IF NOT EXISTS IsRequired    TINYINT(1)    NOT NULL DEFAULT 0
        COMMENT '1 = field is required in every row'
        AFTER DataType,
    ADD COLUMN IF NOT EXISTS MaxLength     INT               NULL DEFAULT NULL
        COMMENT 'Max allowed character length (NULL = unlimited)'
        AFTER IsRequired,
    ADD COLUMN IF NOT EXISTS FormatPattern VARCHAR(200)      NULL DEFAULT NULL
        COMMENT 'Regex or display-format hint, e.g. MM/DD/YYYY or ^\\d{3}-\\d{2}-\\d{4}$'
        AFTER MaxLength;
