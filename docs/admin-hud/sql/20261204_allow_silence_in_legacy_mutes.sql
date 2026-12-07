-- Select the SimpleAdmin database before running this script.
-- Appending SILENCE preserves the ordinal and meaning of every existing value,
-- including the explicit empty string. Historical rows are left as stored.
SET @legacy_mutes_type = (
    SELECT COLUMN_TYPE
    FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'sa_mutes' AND COLUMN_NAME = 'type'
      AND IS_NULLABLE = 'NO' AND COLUMN_DEFAULT = 'GAG'
      AND COLLATION_NAME = 'utf8mb4_general_ci'
);

SET @allow_silence_sql = IF(
    @legacy_mutes_type = 'enum(''GAG'',''MUTE'','''')',
    'ALTER TABLE sa_mutes MODIFY COLUMN type ENUM(''GAG'',''MUTE'','''',''SILENCE'') CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL DEFAULT ''GAG''',
    'SELECT ''No schema change. Check sa_mutes.type if SILENCE is unavailable.'' AS result'
);

PREPARE allow_silence_stmt FROM @allow_silence_sql;
EXECUTE allow_silence_stmt;
DEALLOCATE PREPARE allow_silence_stmt;
