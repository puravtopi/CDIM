-- 015: SFTP pickup job - notification tray, run history, and files already handled
CREATE TABLE IF NOT EXISTS Notifications (
    NotificationId  INT           NOT NULL AUTO_INCREMENT,
    ClientPackageId INT           NULL,
    FileRunId       INT           NULL,
    Severity        VARCHAR(10)   NOT NULL DEFAULT 'info',      -- info | success | warning | error
    Title           VARCHAR(200)  NOT NULL,
    Message         VARCHAR(2000) NULL,
    Source          VARCHAR(200)  NULL,
    Link            VARCHAR(300)  NULL,
    CreatedAt       DATETIME      NOT NULL,                     -- UTC
    IsRead          TINYINT(1)    NOT NULL DEFAULT 0,
    PRIMARY KEY (NotificationId),
    KEY IX_Notifications_Created (CreatedAt)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS PackagePickupRun (
    RunId           INT           NOT NULL AUTO_INCREMENT,
    ClientPackageId INT           NOT NULL,
    TriggerType     VARCHAR(20)   NOT NULL,                     -- Schedule | Manual
    ScheduleDate    DATE          NULL,                         -- the scheduled day this run covers (package time zone)
    StartedAt       DATETIME      NOT NULL,
    FinishedAt      DATETIME      NULL,
    FilesFound      INT           NOT NULL DEFAULT 0,
    FilesProcessed  INT           NOT NULL DEFAULT 0,
    FilesFailed     INT           NOT NULL DEFAULT 0,
    Message         VARCHAR(1000) NULL,
    PRIMARY KEY (RunId),
    KEY IX_PickupRun_Package (ClientPackageId, ScheduleDate)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS PackagePickupFile (
    PickupFileId    INT           NOT NULL AUTO_INCREMENT,
    ClientPackageId INT           NOT NULL,
    FileName        VARCHAR(300)  NOT NULL,
    FileSize        BIGINT        NOT NULL,
    FileModified    DATETIME      NOT NULL,                     -- UTC, whole seconds
    Status          VARCHAR(20)   NOT NULL,                     -- Processed | NotSubmitted | Failed
    FileRunId       INT           NULL,
    ProcessedAt     DATETIME      NOT NULL,
    Message         VARCHAR(2000) NULL,
    PRIMARY KEY (PickupFileId),
    KEY IX_PickupFile_Key (ClientPackageId, FileName(150), FileSize, FileModified)
) ENGINE=InnoDB;
