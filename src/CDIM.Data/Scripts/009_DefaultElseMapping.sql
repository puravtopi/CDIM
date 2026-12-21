-- 009_DefaultElseMapping.sql
-- Every output column gets a saved default mapping: Branch 1 (no conditions,
-- writes the source column, or Blank when no source is set) and an Else that
-- writes nothing. Only columns that have no mapping yet are touched, or whose
-- mapping is the earlier "Else only" default. Safe to run more than once.

-- Columns with a source field
UPDATE PackageOutputColumns
SET    ConversionConfig = CONCAT(
           '{"version":2,"branches":[{"match":"ALL","when":[],"out":{"kind":"column","value":',
           JSON_QUOTE(REPLACE(REPLACE(TRIM(SourceField), '{src.', ''), '}', '')),
           '},"steps":[]}],"else":{"out":{"kind":"blank","value":""},"steps":[]}}')
WHERE  (ConversionConfig IS NULL OR TRIM(ConversionConfig) IN ('', '{}')
        OR ConversionConfig LIKE '{"version":2,"branches":[],"else":{"out":{"kind":"column"%"steps":[]}}')
  AND  SourceField IS NOT NULL AND TRIM(SourceField) <> '';

-- Columns without a source field
UPDATE PackageOutputColumns
SET    ConversionConfig = '{"version":2,"branches":[{"match":"ALL","when":[],"out":{"kind":"blank","value":""},"steps":[]}],"else":{"out":{"kind":"blank","value":""},"steps":[]}}'
WHERE  (ConversionConfig IS NULL OR TRIM(ConversionConfig) IN ('', '{}')
        OR ConversionConfig = '{"version":2,"branches":[],"else":{"out":{"kind":"blank","value":""},"steps":[]}}');
