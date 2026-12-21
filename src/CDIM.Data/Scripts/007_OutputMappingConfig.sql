-- 007_OutputMappingConfig.sql
-- Output & Mapping editor: the branches / conditions / conversion steps for an
-- output column are stored as JSON in PackageOutputColumns.ConversionConfig.
-- Make sure the column can hold the whole JSON (a long mapping can exceed 64 KB
-- of VARCHAR/TEXT limits). Safe to run more than once.

SET @col_type = (
    SELECT DATA_TYPE
    FROM   information_schema.COLUMNS
    WHERE  TABLE_SCHEMA = DATABASE()
      AND  TABLE_NAME   = 'PackageOutputColumns'
      AND  COLUMN_NAME  = 'ConversionConfig'
);

SET @ddl = IF(@col_type IN ('longtext', 'mediumtext', 'json'),
              'SELECT ''ConversionConfig already large enough'' AS info',
              'ALTER TABLE PackageOutputColumns MODIFY COLUMN ConversionConfig LONGTEXT NULL');

PREPARE stmt FROM @ddl;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
