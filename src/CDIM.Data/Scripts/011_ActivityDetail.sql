-- 011_ActivityDetail.sql  (MySQL / MariaDB)
-- 1) Keep the rule code on every stored validation hit, so the Process Summary can group "Issues by Rule".
ALTER TABLE ValidationErrors ADD COLUMN RuleCode VARCHAR(100) NULL;
CREATE INDEX IX_ValidationErrors_Run_Rule ON ValidationErrors (FileRunId, RuleCode, RowNumber);

-- 2) Comments shown on the Process Summary > Comments tab.
CREATE TABLE IF NOT EXISTS FileRunComments (
    CommentId   INT           NOT NULL AUTO_INCREMENT,
    FileRunId   INT           NOT NULL,
    UserName    VARCHAR(150)  NOT NULL,
    UserRole    VARCHAR(50)   NOT NULL DEFAULT '',
    Body        VARCHAR(2000) NOT NULL,
    CreatedAt   DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (CommentId),
    KEY IX_FileRunComments_Run (FileRunId),
    CONSTRAINT FK_FileRunComments_FileRuns FOREIGN KEY (FileRunId) REFERENCES FileRuns (FileRunId) ON DELETE CASCADE
) ENGINE=InnoDB;
